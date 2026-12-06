using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MoleWorld.Platforms.Windows;

/// <summary>One Windows writer for a physical data directory. Its one pipe handle remains open
/// from election until the player has finished saving. No service, marker file or mutex thread is required.</summary>
internal sealed class WindowsManorInstance : IDisposable
{
    private const int MaxUrlBytes = 4096, MaxPending = 32, HeaderBytes = 24;
    private const uint Protocol = 0x3141574D; // MWA1
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly NamedPipeServerStream? listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Queue<string> pending = new();
    private readonly Queue<Guid> accepted = new();
    private readonly object gate = new();
    private readonly Task receiveLoop;
    private Action<string>? post;
    private nint window;
    private bool wantsFocus, disposed;
    internal bool IsPrimary => listener != null;
    internal bool Forwarded { get; }

    private WindowsManorInstance(NamedPipeServerStream? listener, string? initial, bool forwarded)
    {
        this.listener = listener;
        Forwarded = forwarded;
        if (!string.IsNullOrEmpty(initial)) { pending.Enqueue(initial); wantsFocus = true; }
        receiveLoop = listener == null ? Task.CompletedTask : ReceiveAsync(listener);
    }

    internal static WindowsManorInstance Open(string dataRoot, string? activationUrl)
    {
        byte[] message;
        try
        {
            string url = activationUrl ?? string.Empty;
            if (url.Length > MaxUrlBytes || Utf8.GetByteCount(url) > MaxUrlBytes) return new(null, null, false);
            message = new byte[HeaderBytes + Utf8.GetByteCount(url)];
            BinaryPrimitives.WriteUInt32LittleEndian(message, Protocol);
            Guid.NewGuid().TryWriteBytes(message.AsSpan(4, 16));
            BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(20), message.Length - HeaderBytes);
            Utf8.GetBytes(url, message.AsSpan(HeaderBytes));
        }
        catch (EncoderFallbackException) { return new(null, null, false); }

        string name = "MoleWorld.Manor." + DirectoryScope(dataRoot);
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 4000)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, 8192, 256);
            }
            // The kernel rejects a second first-instance handle even while the first is between clients.
            catch (UnauthorizedAccessException) { }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 5 or 231) { }
            if (server != null) return new(server, activationUrl, false);
            int remaining = 4000 - (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (remaining <= 0) break;
            using var attempt = new CancellationTokenSource(Math.Min(800, remaining));
            try
            {
                bool acknowledged = ForwardAsync(name, message, attempt.Token).GetAwaiter().GetResult();
                return new(null, null, acknowledged);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or InvalidOperationException) { }
            catch (UnauthorizedAccessException) { return new(null, null, false); }
        }
        return new(null, null, false);
    }

    // The URL is delivered intact to the platform's main-loop posting callback. Empty messages only focus.
    internal void AttachWindow(nint handle, Action<string> onActivation)
    {
        ArgumentNullException.ThrowIfNull(onActivation);
        if (!IsPrimary) throw new InvalidOperationException("Only the primary player can receive activations.");
        lock (gate)
        {
            if (post != null) throw new InvalidOperationException("A window is already attached.");
            window = handle;
            post = onActivation;
            if (wantsFocus && window != 0) RestoreForeground(window);
            while (pending.TryDequeue(out var url)) post(url);
        }
    }

    private static async Task<bool> ForwardAsync(string name, byte[] message, CancellationToken token)
    {
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(300, token).ConfigureAwait(false);
        if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint owner)) AllowSetForegroundWindow(owner);
        await pipe.WriteAsync(message, token).ConfigureAwait(false);
        var ack = new byte[1];
        await pipe.ReadExactlyAsync(ack, token).ConfigureAwait(false);
        return ack[0] == 1;
    }

    private async Task ReceiveAsync(NamedPipeServerStream pipe)
    {
        var header = new byte[HeaderBytes];
        while (!stop.IsCancellationRequested)
        {
            bool connected = false;
            try
            {
                await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                connected = true;
                using var request = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                request.CancelAfter(900);
                if (!IsLocal(pipe)) continue;
                await pipe.ReadExactlyAsync(header, request.Token).ConfigureAwait(false);
                int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(20));
                if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Protocol || (uint)length > MaxUrlBytes) continue;
                var body = new byte[length];
                if (length != 0) await pipe.ReadExactlyAsync(body, request.Token).ConfigureAwait(false);
                bool ok = Accept(new Guid(header.AsSpan(4, 16)), Utf8.GetString(body));
                await pipe.WriteAsync(new byte[] { ok ? (byte)1 : (byte)0 }, request.Token).ConfigureAwait(false);
                // DisconnectNamedPipe drops unread bytes. Let the caller consume the acknowledgement and close first.
                await pipe.ReadAsync(header.AsMemory(0, 1), request.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or DecoderFallbackException) { }
            finally
            {
                // Reading EOF marks the stream Broken, so IsConnected is already false.
                // Disconnect still has to reset the server handle for the next client.
                if (connected)
                {
                    try { pipe.Disconnect(); }
                    catch (IOException) { }
                }
            }
        }
    }

    private bool Accept(Guid id, string url)
    {
        lock (gate)
        {
            if (disposed) return false;
            if (accepted.Contains(id)) return true; // An acknowledgement can be lost after delivery.
            if (url.Length != 0)
            {
                if (post != null) post(url);
                else if (pending.Count < MaxPending) pending.Enqueue(url);
                else return false;
            }
            if (accepted.Count == 64) accepted.Dequeue();
            accepted.Enqueue(id);
            if (window == 0) wantsFocus = true;
            else RestoreForeground(window);
            return true;
        }
    }

    private static void RestoreForeground(nint handle)
    {
        if (IsIconic(handle)) ShowWindowAsync(handle, 9); // SW_RESTORE
        SetForegroundWindow(handle);
    }

    private static bool IsLocal(NamedPipeServerStream pipe)
    {
        var machine = new StringBuilder(260);
        // The native API returns ERROR_PIPE_LOCAL for a direct local connection. A returned
        // computer name means this is a network connection, irrespective of the name it reports.
        return !GetNamedPipeClientComputerNameW(pipe.SafePipeHandle, machine, (uint)machine.Capacity) &&
            Marshal.GetLastPInvokeError() == 229;
    }

    private static string DirectoryScope(string dataRoot)
    {
        string path = Directory.CreateDirectory(Path.GetFullPath(dataRoot)).FullName;
        using var directory = CreateFileW(path, 0, 7, 0, 3, 0x02000000, 0); // OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS
        if (directory.IsInvalid) throw new IOException("Cannot identify the manor data directory.", Marshal.GetLastPInvokeError());
        if (GetFileInformationByHandleEx(directory, 18, out var id, 24) && (id.Low | id.High) != 0)
        {
            Span<byte> identity = stackalloc byte[24];
            BinaryPrimitives.WriteUInt64LittleEndian(identity, id.Volume);
            BinaryPrimitives.WriteUInt64LittleEndian(identity[8..], id.Low);
            BinaryPrimitives.WriteUInt64LittleEndian(identity[16..], id.High);
            return ScopeHash(identity);
        }

        // A filesystem without 128-bit directory IDs can still resolve junctions and alternate path spellings.
        var final = new StringBuilder(512);
        uint size = GetFinalPathNameByHandleW(directory, final, (uint)final.Capacity, 0);
        if (size >= final.Capacity)
        {
            final = new(checked((int)size + 1));
            size = GetFinalPathNameByHandleW(directory, final, (uint)final.Capacity, 0);
        }
        if (size == 0 || size >= final.Capacity) throw new IOException("Cannot resolve the manor data directory.", Marshal.GetLastPInvokeError());
        return ScopeHash(Utf8.GetBytes(final.ToString().ToUpperInvariant()));
    }

    private static string ScopeHash(ReadOnlySpan<byte> identity) =>
        Convert.ToHexStringLower(SHA256.HashData(identity).AsSpan(0, 16));

    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; }
        stop.Cancel();
        try { receiveLoop.GetAwaiter().GetResult(); }
        finally { listener?.Dispose(); stop.Dispose(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DirectoryId { public ulong Volume, Low, High; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out DirectoryId info, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder name, uint size, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool GetNamedPipeClientComputerNameW(SafePipeHandle pipe, StringBuilder name, uint size);
    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint window, int command);
}
