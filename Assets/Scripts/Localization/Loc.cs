using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Idioma del juego. No cambia los textos guardados: los traduce al dibujarlos
/// (ITextPreprocessor de TextMeshPro), así cada jugador ve su propio idioma.
/// </summary>
public static class Loc
{
    private const string PrefKey = "Mishra.Language";

    public static bool IsEnglish { get; private set; }

    private static readonly Dictionary<string, string> cache = new();
    private static List<(Regex pattern, string result)> toEnglish, toSpanish;

    public static void SetEnglish(bool english)
    {
        IsEnglish = english;
        PlayerPrefs.SetInt(PrefKey, english ? 1 : 0);
        PlayerPrefs.Save();
        cache.Clear();
        LocRunner.RefreshAll();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        IsEnglish = PlayerPrefs.GetInt(PrefKey, 0) == 1;
        cache.Clear();
        toEnglish = BuildPatterns(LocalizationTable.SpanishToEnglish);
        toSpanish = BuildPatterns(LocalizationTable.EnglishToSpanish);
    }

    public static string T(string text)
    {
        if (string.IsNullOrEmpty(text) || toEnglish == null) return text;
        if (cache.TryGetValue(text, out string cached)) return cached;

        string result = Translate(text);
        if (cache.Count > 3000) cache.Clear();
        cache[text] = result;
        return result;
    }

    // Plantillas con {0}, {1}...; las más específicas primero.
    private static List<(Regex, string)> BuildPatterns(Dictionary<string, string> table)
        => table
            .Where(p => Regex.IsMatch(p.Key, @"\{\d\}"))
            .OrderByDescending(p => Regex.Replace(p.Key, @"\{\d\}", "").Length)
            .Select(p => (new Regex(
                "^" + Regex.Replace(Regex.Escape(p.Key), @"\\\{(\d)}", "(?<a$1>.+?)") + "$"), p.Value))
            .ToList();

    private static string Translate(string text)
    {
        var table = IsEnglish ? LocalizationTable.SpanishToEnglish : LocalizationTable.EnglishToSpanish;

        // Texto completo (descripciones, nombres, etc.).
        if (table.TryGetValue(Regex.Replace(text, @"\s+", " ").Trim(), out string exact))
            return exact;

        // Varias líneas o etiquetas <color>, <pos>...: se traduce cada tramo.
        string[] parts = Regex.Split(text, @"(\n|<[^<>]+>)");
        if (parts.Length > 1)
            return string.Concat(parts.Select(p => p.StartsWith("<") || p == "\n" ? p : T(p)));

        string core = text.Trim();
        if (core.Length == 0) return text;

        string translated = TranslateLine(core, table);
        return translated == core ? text : text.Replace(core, translated);
    }

    private static string TranslateLine(string line, Dictionary<string, string> table)
    {
        if (table.TryGetValue(line, out string exact)) return exact;

        foreach (var (pattern, result) in IsEnglish ? toEnglish : toSpanish)
        {
            Match match = pattern.Match(line);
            if (match.Success)
                return Regex.Replace(result, @"\{(\d)\}", m => T(match.Groups["a" + m.Groups[1].Value].Value));
        }

        // "Nombre x3", "Nombre 1/2", "Cofre [E]": se traduce solo el nombre.
        Match suffix = Regex.Match(line, @"^(.+?)((?:\s+\(x\d+\))|(?:\s+x\d+\.?)|(?::?\s+\d+\s*/\s*\d+)|(?:\s+\[\w+\]))$");
        if (suffix.Success)
            return T(suffix.Groups[1].Value) + suffix.Groups[2].Value;

        // "- Objetivo"
        if (line.StartsWith("- "))
            return "- " + T(line.Substring(2));

        // Títulos en mayúsculas (GUERRERO, etc.).
        if (line.Length > 2 && line == line.ToUpper())
        {
            foreach (var pair in table)
                if (string.Equals(pair.Key, line, System.StringComparison.OrdinalIgnoreCase))
                    return pair.Value.ToUpper();
        }

        // Listas: "50 XP, 20 de oro".
        if (line.Contains(", "))
            return string.Join(", ", line.Split(new[] { ", " }, System.StringSplitOptions.None).Select(T));

        return line;
    }
}

/// <summary>Conecta el traductor con cada texto de TextMeshPro que aparece.</summary>
public class LocRunner : MonoBehaviour, ITextPreprocessor
{
    private static LocRunner instance;
    private readonly HashSet<TMP_Text> pending = new();

    public string PreprocessText(string text) => Loc.T(text);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var go = new GameObject("Localization");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<LocRunner>();
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(instance.OnTextChanged);
        SceneManager.sceneLoaded += instance.OnSceneLoaded;
        RefreshAll();
    }

    private void OnDestroy()
    {
        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RefreshAll();

    public static void RefreshAll()
    {
        if (instance == null) return;
        foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            instance.Hook(text);
    }

    // No se modifica el texto durante el redibujado: se deja para LateUpdate.
    private void OnTextChanged(Object changed)
    {
        if (changed is TMP_Text text && text.textPreprocessor == null)
            pending.Add(text);
    }

    private void LateUpdate()
    {
        if (pending.Count == 0) return;
        foreach (TMP_Text text in pending.ToList())
            if (text != null) Hook(text);
        pending.Clear();
    }

    private void Hook(TMP_Text text)
    {
        // Lo que escribe el jugador no se traduce.
        var input = text.GetComponentInParent<TMP_InputField>(true);
        if (input != null && input.textComponent == text) return;

        text.textPreprocessor = this;
        text.ForceMeshUpdate(true, true);
    }
}
