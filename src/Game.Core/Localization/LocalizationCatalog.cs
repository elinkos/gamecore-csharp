using System.Text.RegularExpressions;
using Game.Core.Model;
using Game.Core.Serialization;

namespace Game.Core.Localization;

public sealed record LocalizationSnapshot(string ActiveLocale);

/// <summary>
/// 通用多语言本地化解析器：支持语种切换、回退链、{key}/$key$ 参数插值及按缺失策略诊断。
/// </summary>
public sealed partial class LocalizationCatalog
{
    public const string DefaultExtensionModuleId = "core.localization";

    private readonly Dictionary<string, Dictionary<string, string>> _tables = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> _fallbackChain;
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
                copy[entry.Key] = entry.Value;
            }

            _tables[pair.Key.Trim()] = copy;
        }

        _fallbackChain = fallbackChain is null
            ? []
            : fallbackChain.Where(static s => !string.IsNullOrWhiteSpace(s)).Select(static s => s.Trim()).ToArray();
        _throwOnMissingKey = throwOnMissingKey;
        SetLocale(initialLocale);
    }

    public string ActiveLocale { get; private set; } = string.Empty;

    public IReadOnlyList<string> AvailableLocales =>
        _tables.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToArray();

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

    public bool HasKey(string key) => TryResolveRaw(key, out _);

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
        if (_tables.TryGetValue(ActiveLocale, out var current) && current.TryGetValue(key, out var hit))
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

            if (_tables.TryGetValue(fallback, out var fb) && fb.TryGetValue(key, out hit))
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

        return PlaceholderPattern().Replace(template, match =>
        {
            var tokenName = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            return args.TryGetValue(tokenName, out var replacement) ? replacement : match.Value;
        });
    }

    [GeneratedRegex(@"\{([A-Za-z0-9_.\-]+)\}|\$([A-Za-z0-9_.\-]+)\$", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    public LocalizationSnapshot ToSnapshot() => new(ActiveLocale);

    public void Restore(LocalizationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        SetLocale(snapshot.ActiveLocale);
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), GameCoreJsonContext.PortableDefault.LocalizationSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, GameCoreJsonContext.PortableDefault.LocalizationSnapshot, out var snapshot)
            || snapshot is null)
        {
            return false;
        }

        Restore(snapshot);
        return true;
    }
}
