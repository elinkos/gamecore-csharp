using Game.Foundation.Model;
using Game.Foundation.Serialization;


namespace Game.Foundation.Localization;

public sealed record LocalizationSnapshot(string ActiveLocale);

/// <summary>
/// 通用多语言本地化解析器：支持语种切换、回退链、{key}/$key$ 参数插值及按缺失策略诊断。
/// </summary>
public sealed class LocalizationCatalog
{
    public const string DefaultExtensionModuleId = "core.localization";

    private readonly Dictionary<string, Dictionary<string, string>> _tables = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> _fallbackChain;
    private readonly IReadOnlyList<string> _availableLocales;
    private readonly bool _throwOnMissingKey;

    public LocalizationCatalog(
        string initialLocale,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> tables,
        IReadOnlyList<string>? fallbackChain = null,
        bool throwOnMissingKey = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(initialLocale);
        ArgumentNullException.ThrowIfNull(tables);

        foreach (var pair in tables)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);
            ArgumentNullException.ThrowIfNull(pair.Value);
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in pair.Value)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(entry.Key);
                ArgumentNullException.ThrowIfNull(entry.Value);
                copy[entry.Key.Trim()] = entry.Value;
            }

            _tables[pair.Key.Trim()] = copy;
        }

        _fallbackChain = fallbackChain is null
            ? []
            : fallbackChain.Where(static s => !string.IsNullOrWhiteSpace(s)).Select(static s => s.Trim()).ToArray();
        _availableLocales = _tables.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToArray();
        _throwOnMissingKey = throwOnMissingKey;
        SetLocale(initialLocale);
    }

    public string ActiveLocale { get; private set; } = string.Empty;

    public IReadOnlyList<string> AvailableLocales => _availableLocales;

    public void SetLocale(string locale)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        var key = locale.Trim();
        if (!_tables.ContainsKey(key))
        {
            throw new KeyNotFoundException($"Unknown locale '{key}'.");
        }

        ActiveLocale = key;
    }

    public bool HasKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return TryResolveRaw(key, out _);
    }

    public bool TryTranslate(
        string key,
        out string text,
        IReadOnlyDictionary<string, string>? args = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (!TryResolveRaw(key, out var raw))
        {
            text = string.Empty;
            return false;
        }

        text = Interpolate(raw, args);
        return true;
    }

    public string Format(string key, IReadOnlyDictionary<string, string>? args = null)
    {
        if (TryTranslate(key, out var text, args))
        {
            return text;
        }

        if (_throwOnMissingKey)
        {
            throw new KeyNotFoundException($"Localization key '{key}' was not found in locale '{ActiveLocale}'.");
        }

        return $"[{key}]";
    }

    private bool TryResolveRaw(string key, out string raw)
    {
        var trimmed = key.Trim();
        if (_tables.TryGetValue(ActiveLocale, out var current) && current.TryGetValue(trimmed, out var hit))
        {
            raw = hit;
            return true;
        }

        foreach (var fallback in _fallbackChain)
        {
            if (string.Equals(fallback, ActiveLocale, StringComparison.Ordinal))
            {
                continue;
            }

            if (_tables.TryGetValue(fallback, out var fb) && fb.TryGetValue(trimmed, out hit))
            {
                raw = hit;
                return true;
            }
        }

        raw = string.Empty;
        return false;
    }

    private static string Interpolate(string template, IReadOnlyDictionary<string, string>? args)
    {
        if (args is null || args.Count == 0 || (!template.Contains('{') && !template.Contains('$')))
        {
            return template;
        }

        System.Text.StringBuilder? sb = null;
        var i = 0;
        while (i < template.Length)
        {
            var ch = template[i];
            if (ch == '{' || ch == '$')
            {
                var close = ch == '{' ? '}' : '$';
                var end = i + 1;
                while (end < template.Length && IsTokenChar(template[end]))
                {
                    end++;
                }

                if (end > i + 1 && end < template.Length && template[end] == close)
                {
                    var token = template[(i + 1)..end];
                    if (args.TryGetValue(token, out var replacement))
                    {
                        sb ??= new System.Text.StringBuilder(template.Length + 16);
                        sb.Append(replacement);
                        i = end + 1;
                        continue;
                    }
                }
            }

            if (sb is null && i == template.Length - 1)
            {
                return template;
            }

            if (sb is null)
            {
                sb = new System.Text.StringBuilder(template.Length);
                sb.Append(template, 0, i);
            }

            sb.Append(ch);
            i++;
        }

        return sb?.ToString() ?? template;
    }

    private static bool IsTokenChar(char ch) =>
        (ch >= 'A' && ch <= 'Z')
        || (ch >= 'a' && ch <= 'z')
        || (ch >= '0' && ch <= '9')
        || ch == '_' || ch == '.' || ch == '-';

    public LocalizationSnapshot ToSnapshot() => new(ActiveLocale);

    public void Restore(LocalizationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        SetLocale(snapshot.ActiveLocale);
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), FoundationJsonContext.PortableDefault.LocalizationSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, FoundationJsonContext.PortableDefault.LocalizationSnapshot, out var snapshot)
            || snapshot is null)
        {
            return false;
        }

        Restore(snapshot);
        return true;
    }
}
