using System.Text;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

internal sealed class ManorLanguage(Localization localization, ResourceManager resources)
{
    internal const string Simplified = "zh-Hans", Traditional = "zh-Hant", English = "en";
    private Dictionary<char, string[]> phrases = [];
    private Dictionary<string, string> assets = [];
    private IReadOnlyDictionary<string, string> labels = new Dictionary<string, string>();
    private readonly Dictionary<string, string> cache = new(StringComparer.Ordinal);
    internal string Culture => localization.Culture;

    internal static string Match(string? tag)
    {
        var parts = (tag ?? "").Trim().Replace('_', '-').ToLowerInvariant().Split('-');
        if (parts[0] == "en") return English;
        if (parts[0] != "zh") return Simplified;
        if (parts.Contains("hans")) return Simplified;
        return parts.Any(p => p is "hant" or "tw" or "hk" or "mo") ? Traditional : Simplified;
    }

    internal void Select(string culture)
    {
        if (culture == Simplified)
        {
            localization.SetCulture(culture);
            phrases.Clear();
            assets.Clear();
            labels = new Dictionary<string, string>();
        }
        else
        {
            ResourceId id = new("mole", culture == English ? "English_Language" : "Traditional_Language");
            using var table = resources.Get<LocalizationTable>(id).Load();
            localization.SetCulture(culture, id);
            labels = table.Value.Strings;
            assets = labels.Where(kv => kv.Key.StartsWith("asset/", StringComparison.Ordinal))
                .ToDictionary(kv => kv.Key[6..], kv => kv.Value, StringComparer.Ordinal);
            phrases = labels.Keys.Where(s => s.Length > 0 && HasHan(s) && !s.Contains('{'))
                .GroupBy(s => s[0]).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Length).ToArray());
        }
        cache.Clear();
    }

    internal string Asset(string id) => assets.GetValueOrDefault(id, id);

    private static bool HasHan(string text) => text.AsSpan().IndexOfAnyInRange('\u3400', '\u9fff') >= 0;
    private static string Key(string text) => text.Replace("\\", "\\\\").Replace("\n", "\\n");

    internal string Format(FormattableString message)
    {
        if (Culture == Simplified) return message.ToString();
        string format = labels.TryGetValue(Key(message.Format), out var translation) ? translation : message.Format;
        var values = message.GetArguments();
        for (int i = 0; i < values.Length; i++)
            if (values[i] is string text) values[i] = Text(text);
        return string.Format(localization.NumberFormat, format, values);
    }

    internal string Text(string text)
    {
        if (Culture == Simplified || string.IsNullOrEmpty(text) || !HasHan(text)) return text;
        if (cache.TryGetValue(text, out var saved)) return saved;
        string key = Key(text);
        string result = labels.TryGetValue(key, out var exact) ? exact : TranslateParts(text);
        if (cache.Count >= 2048) cache.Clear();
        return cache[text] = result;
    }

    // Older views concatenate catalog names, currency labels and counters. Resolve
    // the longest known pieces while preserving numbers and intervening punctuation.
    private string TranslateParts(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length;)
        {
            string? match = null;
            if (phrases.TryGetValue(text[i], out var candidates))
                foreach (string candidate in candidates)
                    if (text.AsSpan(i).StartsWith(candidate, StringComparison.Ordinal)) { match = candidate; break; }
            if (match == null) { result.Append(text[i++]); continue; }
            string value = localization.Translate(match);
            if (Culture == English && result.Length > 0 && char.IsAsciiLetterOrDigit(result[^1]) &&
                value.Length > 0 && char.IsAsciiLetterOrDigit(value[0])) result.Append(' ');
            result.Append(value);
            i += match.Length;
            if (Culture == English && i < text.Length && char.IsAsciiLetterOrDigit(text[i]) &&
                result.Length > 0 && char.IsAsciiLetterOrDigit(result[^1])) result.Append(' ');
        }
        return result.ToString();
    }
}
