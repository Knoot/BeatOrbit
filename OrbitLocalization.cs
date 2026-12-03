using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BGLib.Polyglot;
using TMPro;
using UnityEngine;
#if BEATORBIT_GAME_1_40_8
using LocalizationLanguage = BGLib.Polyglot.Language;
#endif

namespace BeatOrbit;

internal sealed class OrbitLocalization : ILocalize
{
    private const string Prefix = "BEATORBIT_";
    private static readonly OrbitLocalization Listener = new();
    private static readonly FieldInfo? LanguageStrings =
#if BEATORBIT_GAME_1_40_8
        typeof(LocalizationImporter).GetField("languageStrings", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
#else
        typeof(LocalizationModel).GetField("_languageStrings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
#endif
    private static readonly Dictionary<string, (string English, string Russian)> Translations = ReadTranslations();
    private static readonly Dictionary<string, string> Cache = new();
    private static LocalizationModel? _model;
    internal static event Action? Changed;

    internal static void Initialize()
    {
        var model = Localization.Instance;
        if (model == null || ReferenceEquals(model, _model)) return;
        _model = model;
        model.AddOnLocalizeEvent(Listener);
        Refresh(model);
    }

    public void OnLocalize(LocalizationModel localization) => Refresh(localization);

    private static void Refresh(LocalizationModel model)
    {
        if (LanguageStrings?.GetValue(LanguageStrings.IsStatic ? null : model) is IDictionary<string, List<string>> strings)
        {
            var russian = (int)LocalizationLanguage.Russian;
            var count = Math.Max(russian, (int)model.SelectedLanguage) + 1;
            foreach (var entry in Translations)
            {
                if (strings.ContainsKey(entry.Key)) continue;
                var languages = new List<string>(count);
                for (var i = 0; i < count; i++)
                    languages.Add(i == russian ? entry.Value.Russian :
                        i == (int)LocalizationLanguage.English ? entry.Value.English : string.Empty);
                strings.Add(entry.Key, languages);
            }
        }
        Cache.Clear();
        Changed?.Invoke();
    }

    internal static string Text(string key)
    {
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) key = Prefix + key;
        if (Cache.TryGetValue(key, out var value)) return value;
        if (!Translations.TryGetValue(key, out var translation)) return key;
        if (_model != null && _model.TryGet(key, _model.SelectedLanguage, out var localized) &&
            localized != key && !string.IsNullOrWhiteSpace(localized))
            value = localized;
        else
            value = _model?.SelectedLanguage == LocalizationLanguage.Russian ? translation.Russian : translation.English;
        return Cache[key] = value;
    }

    internal static string Choice(string value)
    {
        var key = Prefix + value.Replace(" + ", "_").Replace("+", "_PLUS")
            .Replace(' ', '_').Replace('-', '_').ToUpperInvariant();
        return Translations.ContainsKey(key) ? Text(key) : value;
    }

    internal static string Format(string key, params object[] args) => string.Format(Text(key), args);

    internal static void UpdateLabels(Component view, Dictionary<TMP_Text, string> labels)
    {
        foreach (var label in view.GetComponentsInChildren<TMP_Text>(true))
            if (label.text is { } key && key.StartsWith(Prefix, StringComparison.Ordinal) && Translations.ContainsKey(key))
            {
                labels[label] = key;
                FitLabel(label);
            }
        foreach (var pair in labels)
            if (pair.Key != null) pair.Key.text = Text(pair.Value);
    }

    internal static void FitLabel(TMP_Text label)
    {
        if (!label.enableAutoSizing)
        {
            label.fontSizeMin = label.fontSize * 0.7f;
            label.fontSizeMax = label.fontSize;
            label.enableAutoSizing = true;
        }
#if BEATORBIT_GAME_1_40_8
        label.enableWordWrapping = false;
#else
        label.textWrappingMode = TextWrappingModes.NoWrap;
#endif
    }

    private static Dictionary<string, (string English, string Russian)> ReadTranslations()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        using var stream = typeof(OrbitLocalization).Assembly.GetManifestResourceStream("BeatOrbit.Assets.Localization.csv")!;
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var cells = line.Split(',');
            if (cells.Length == 3 && cells[0].StartsWith(Prefix, StringComparison.Ordinal))
                result.Add(cells[0], (cells[1], cells[2]));
        }
        return result;
    }
}
