using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace WinBins.Services
{
    public sealed class LanguageOption
    {
        public string Code { get; }
        public string NativeName { get; }

        public LanguageOption(string code, string nativeName)
        {
            Code = code;
            NativeName = nativeName;
        }

        public override string ToString()
        {
            if (string.Equals(Code, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return L.T("settings.language.auto");
            }
            return NativeName;
        }
    }

    /// <summary>
    /// Lightweight JSON-backed localization service with embedded UTF-8 locale resources
    /// (en, es, fr, de, ja, ko, zh, hi), automatic English fallback, optional user override
    /// files in %LocalAppData%\WinBins\locales\&lt;code&gt;.json, and live LanguageChanged notifications.
    /// </summary>
    public static class LocalizationService
    {
        private const string ResourcePrefix = "WinBins.Resources.Locales.";

        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, string> FallbackStrings = new Dictionary<string, string>(StringComparer.Ordinal);
        private static Dictionary<string, string> _activeStrings = new Dictionary<string, string>(StringComparer.Ordinal);
        private static bool _initialized;

        public static string ConfiguredLanguageCode { get; private set; } = "auto";
        public static string EffectiveLanguageCode { get; private set; } = "en";

        public static event Action LanguageChanged;

        public static readonly IReadOnlyList<LanguageOption> SupportedLanguages = new List<LanguageOption>
        {
            new LanguageOption("auto", "System Default"),
            new LanguageOption("en", "English"),
            new LanguageOption("es", "Español (Spanish)"),
            new LanguageOption("fr", "Français (French)"),
            new LanguageOption("de", "Deutsch (German)"),
            new LanguageOption("pl", "Polski (Polish)"),
            new LanguageOption("ja", "日本語 (Japanese)"),
            new LanguageOption("ko", "한국어 (Korean)"),
            new LanguageOption("zh", "中文 (Chinese)"),
            new LanguageOption("hi", "हिन्दी (Hindi)")
        };

        private static readonly HashSet<string> SupportedConcreteCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "en", "es", "fr", "de", "pl", "ja", "ko", "zh", "hi"
        };

        public static void Initialize(string languageCode = "auto")
        {
            lock (SyncLock)
            {
                if (!_initialized)
                {
                    FallbackStrings.Clear();
                    LoadEmbeddedLocaleInto("en", FallbackStrings);
                    _initialized = true;
                }
            }

            SetLanguage(languageCode, raiseEvent: false);
        }

        public static string ResolveEffectiveCode(string configuredCode)
        {
            string code = (configuredCode ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(code) || code == "auto")
            {
                try
                {
                    string sysTwoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                    if (SupportedConcreteCodes.Contains(sysTwoLetter))
                        return sysTwoLetter;
                }
                catch
                {
                }
                return "en";
            }

            if (SupportedConcreteCodes.Contains(code))
                return code;

            if (code.Length >= 2)
            {
                string two = code.Substring(0, 2);
                if (SupportedConcreteCodes.Contains(two))
                    return two;
            }

            return "en";
        }

        public static void SetLanguage(string languageCode, bool raiseEvent = true)
        {
            string normalizedConfigured = string.IsNullOrWhiteSpace(languageCode)
                ? "auto"
                : languageCode.Trim().ToLowerInvariant();
            if (normalizedConfigured != "auto" && !SupportedConcreteCodes.Contains(normalizedConfigured))
            {
                normalizedConfigured = "auto";
            }

            string effective = ResolveEffectiveCode(normalizedConfigured);

            bool changed;
            lock (SyncLock)
            {
                if (!_initialized)
                {
                    FallbackStrings.Clear();
                    LoadEmbeddedLocaleInto("en", FallbackStrings);
                    _initialized = true;
                }

                changed = !string.Equals(ConfiguredLanguageCode, normalizedConfigured, StringComparison.OrdinalIgnoreCase) ||
                          !string.Equals(EffectiveLanguageCode, effective, StringComparison.OrdinalIgnoreCase) ||
                          _activeStrings.Count == 0;

                var merged = new Dictionary<string, string>(FallbackStrings, StringComparer.Ordinal);
                if (!string.Equals(effective, "en", StringComparison.OrdinalIgnoreCase))
                {
                    LoadEmbeddedLocaleInto(effective, merged);
                }

                // Optional user override file: %LocalAppData%\WinBins\locales\<code>.json
                TryLoadUserOverrideLocaleInto(effective, merged);

                _activeStrings = merged;
                ConfiguredLanguageCode = normalizedConfigured;
                EffectiveLanguageCode = effective;
            }

            if (raiseEvent && changed)
            {
                LanguageChanged?.Invoke();
            }
        }

        public static string GetString(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            if (!_initialized)
            {
                Initialize("auto");
            }

            Dictionary<string, string> current = _activeStrings;
            if (current != null && current.TryGetValue(key, out string value) && value != null)
            {
                return value;
            }

            if (FallbackStrings.TryGetValue(key, out string fallback) && fallback != null)
            {
                return fallback;
            }

            return key;
        }

        public static string GetString(string key, params object[] args)
        {
            string fmt = GetString(key);
            if (args == null || args.Length == 0)
                return fmt;

            try
            {
                return string.Format(CultureInfo.CurrentCulture, fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        private static void LoadEmbeddedLocaleInto(string code, Dictionary<string, string> target)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                string resName = ResourcePrefix + code.ToLowerInvariant() + ".json";
                using (Stream stream = asm.GetManifestResourceStream(resName))
                {
                    if (stream == null)
                        return;

                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string json = reader.ReadToEnd();
                        ParseFlatJsonObjectInto(json, target);
                    }
                }
            }
            catch
            {
            }
        }

        private static void TryLoadUserOverrideLocaleInto(string code, Dictionary<string, string> target)
        {
            try
            {
                string overridePath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WinBins",
                    "locales",
                    code.ToLowerInvariant() + ".json");

                if (File.Exists(overridePath))
                {
                    string json = File.ReadAllText(overridePath, Encoding.UTF8);
                    ParseFlatJsonObjectInto(json, target);
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Zero-dependency flat JSON object parser supporting full UTF-8, escape sequences (\n, \r, \t, \", \\, \uXXXX).
        /// </summary>
        private static void ParseFlatJsonObjectInto(string json, Dictionary<string, string> target)
        {
            if (string.IsNullOrWhiteSpace(json))
                return;

            int i = 0;
            int len = json.Length;

            void SkipWs()
            {
                while (i < len && char.IsWhiteSpace(json[i]))
                    i++;
            }

            string ReadJsonString()
            {
                if (i >= len || json[i] != '"')
                    return null;
                i++; // skip opening quote

                var sb = new StringBuilder();
                while (i < len)
                {
                    char c = json[i++];
                    if (c == '"')
                        return sb.ToString();

                    if (c == '\\' && i < len)
                    {
                        char esc = json[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 4 <= len)
                                {
                                    string hex = json.Substring(i, 4);
                                    if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort codeUnit))
                                    {
                                        sb.Append((char)codeUnit);
                                    }
                                    i += 4;
                                }
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            SkipWs();
            if (i < len && json[i] == '{')
                i++;

            while (i < len)
            {
                SkipWs();
                if (i >= len || json[i] == '}')
                    break;

                if (json[i] == ',')
                {
                    i++;
                    continue;
                }

                string key = ReadJsonString();
                if (key == null)
                    break;

                SkipWs();
                if (i < len && json[i] == ':')
                    i++;

                SkipWs();
                string value = ReadJsonString();
                if (value == null)
                    break;

                target[key] = value;
            }
        }
    }

    /// <summary>
    /// Concise localization lookup helper (e.g. L.T("nav.settings")).
    /// </summary>
    public static class L
    {
        public static string T(string key) => LocalizationService.GetString(key);
        public static string T(string key, params object[] args) => LocalizationService.GetString(key, args);
    }
}
