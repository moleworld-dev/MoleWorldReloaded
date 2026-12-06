param([Parameter(Mandatory)][string]$Nro, [Parameter(Mandatory)][string]$Title)
$ErrorActionPreference = 'Stop'
$titleBytes = [Text.Encoding]::UTF8.GetBytes($Title)
if ($titleBytes.Length -ge 0x200) { throw 'Switch title exceeds the NACP name field.' }
$stream = [IO.File]::Open($Nro, 'Open', 'ReadWrite', 'None')
try {
    $reader = [IO.BinaryReader]::new($stream, [Text.Encoding]::UTF8, $true)
    $stream.Position = 0x10
    if ([Text.Encoding]::ASCII.GetString($reader.ReadBytes(4)) -ne 'NRO0') { throw 'Invalid NRO header.' }
    $stream.Position = 0x18
    [long]$assets = $reader.ReadUInt32()
    $stream.Position = $assets
    if ([Text.Encoding]::ASCII.GetString($reader.ReadBytes(4)) -ne 'ASET') { throw 'Missing NRO assets.' }
    $stream.Position = $assets + 0x18
    [long]$nacp = $assets + $reader.ReadUInt64()
    if ($reader.ReadUInt64() -ne 0x4000 -or $nacp -lt $assets + 0x38 -or $nacp + 0x4000 -gt $stream.Length) {
        throw 'Invalid NRO language metadata.'
    }
    $name = [byte[]]::new(0x200)
    $titleBytes.CopyTo($name, 0)
    for ($locale = 0; $locale -lt 16; $locale++) {
        $offset = $nacp + $locale * 0x300
        $stream.Position = $offset
        if ($stream.ReadByte() -eq 0) { continue }
        $stream.Position = $offset
        $stream.Write($name, 0, $name.Length)
    }
} finally { $stream.Dispose() }
