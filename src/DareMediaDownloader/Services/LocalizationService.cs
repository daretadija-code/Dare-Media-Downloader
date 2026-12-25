using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace DareMediaDownloader.Services;

public sealed record LanguageOption(string Code, string NativeName)
{
    public override string ToString() => NativeName;
}

public sealed class LocalizationService : INotifyPropertyChanged
{
    public const string DefaultLanguageCode = "en";

    public static readonly IReadOnlyList<LanguageOption> SupportedLanguages =
    [
        new("en", "English"),
        new("sr-Latn", "Srpski (latinica)"),
        new("sr-Cyrl", "Српски (ћирилица)"),
        new("hr", "Hrvatski"),
        new("bs", "Bosanski"),
        new("de", "Deutsch"),
        new("fr", "Français"),
        new("es", "Español"),
        new("it", "Italiano"),
        new("ru", "Русский"),
        new("pt", "Português"),
        new("pl", "Polski"),
        new("tr", "Türkçe"),
        new("nl", "Nederlands"),
        new("uk", "Українська"),
        new("cs", "Čeština"),
        new("ro", "Română"),
        new("bg", "Български"),
        new("el", "Ελληνικά"),
        new("hu", "Magyar")
    ];

    private readonly Dictionary<string, Dictionary<string, string>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _englishFallback = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _current = new(StringComparer.OrdinalIgnoreCase);
    private string _currentLanguage = DefaultLanguageCode;

    public LocalizationService()
    {
        _englishFallback = LoadLanguageDictionary(DefaultLanguageCode);
        _current = _englishFallback;
    }

    public static string NormalizeLanguageCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return DefaultLanguageCode;
        var c = code.Trim();
        if (c.Equals("sr", StringComparison.OrdinalIgnoreCase) || c.Equals("sr-latn", StringComparison.OrdinalIgnoreCase))
            return "sr-Latn";
        if (c.Equals("sr-cyrl", StringComparison.OrdinalIgnoreCase))
            return "sr-Cyrl";

        var match = SupportedLanguages.FirstOrDefault(l => l.Code.Equals(c, StringComparison.OrdinalIgnoreCase));
        return match?.Code ?? DefaultLanguageCode;
    }

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            var normalized = NormalizeLanguageCode(value);
            if (!string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _currentLanguage = normalized;
                var loaded = LoadLanguageDictionary(normalized);
                if (loaded.Count > 0)
                    _current = loaded;

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            }
        }
    }

    public string this[string key]
    {
        get
        {
            if (_current.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                return val;
            if (_englishFallback.TryGetValue(key, out var enVal) && !string.IsNullOrWhiteSpace(enVal))
                return enVal;
            return key;
        }
    }

    public IReadOnlyDictionary<string, string> GetDictionaryForTesting(string code) =>
        LoadLanguageDictionary(NormalizeLanguageCode(code));

    private Dictionary<string, string> LoadLanguageDictionary(string code)
    {
        if (_cache.TryGetValue(code, out var existing))
            return existing;

        var asm = Assembly.GetExecutingAssembly();
        var suffix = $".Resources.Localization.{code}.json";
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

        if (resName != null)
        {
            using var stream = asm.GetManifestResourceStream(resName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                var json = reader.ReadToEnd();
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (parsed != null)
                {
                    var ci = new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase);
                    _cache[code] = ci;
                    return ci;
                }
            }
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
