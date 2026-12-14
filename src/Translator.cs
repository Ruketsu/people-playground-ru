// Русификатор People Playground.
// Сборка PPRus.dll подключается к игре через ScriptingAssemblies.json + RuntimeInitializeOnLoads.json
// (это штатный механизм Unity, сторонние загрузчики не нужны). Синтаксис — C# 5 (собирается csc из .NET Framework).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RussianTranslation
{
    public static class Bootstrap
    {
        // Вызывается Unity при запуске игры (см. RuntimeInitializeOnLoads.json).
        public static void Init()
        {
            try
            {
                Translator.Ensure();
            }
            catch (Exception e)
            {
                Debug.LogError("[RU] Ошибка запуска русификатора: " + e);
            }
        }
    }

    public class Config
    {
        // Сохранять непереведённые строки и список предметов в RussianTranslation/ru_dump.json.
        public bool CollectStrings = false;
        // Имена системных шрифтов для кириллицы (если в шрифте игры её нет).
        public string[] FallbackFonts = new string[] { "Arial", "Segoe UI", "Tahoma", "Verdana" };
    }

    public class Translator : MonoBehaviour
    {
        public const string Version = "1.0";

        private static Translator instance;
        private static string rootDir;
        private static Config config = new Config();

        private static Dictionary<string, string> exact;
        private static Dictionary<string, string> exactLower;
        private static List<KeyValuePair<Regex, string>> templates;
        private static readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        private static readonly HashSet<string> produced = new HashSet<string>();

        // Сбор строк для переводчиков.
        private static readonly HashSet<string> reportedMissing = new HashSet<string>();
        private static readonly List<string> missingList = new List<string>();
        private static readonly Dictionary<string, Dictionary<string, string>> catalogDump = new Dictionary<string, Dictionary<string, string>>();
        private static bool dumpDirty;

        private static readonly Regex hasLetters = new Regex("[A-Za-z]{2,}");
        private static readonly Regex hasCyrillic = new Regex("[Ѐ-ӿ]");
        private static readonly Regex wrapTags = new Regex("^((?:\\s|<[^>]+>)*)(.*?)((?:\\s|<[^>]+>)*)$", RegexOptions.Singleline);
        private static readonly Regex trailingPunct = new Regex("^(.*?)([\\s:.!?…]+)$", RegexOptions.Singleline);
        private static readonly Regex placeholder = new Regex("\\{(\\d)\\}");

        private readonly HashSet<TMP_Text> pending = new HashSet<TMP_Text>();
        private readonly Dictionary<int, bool> skipCache = new Dictionary<int, bool>();
        private readonly HashSet<int> patchedFonts = new HashSet<int>();
        private TMP_FontAsset cyrillicFallback;
        private bool inHandler;
        private float nextSweep;
        private float nextFontCheck;
        private float nextCatalogCheck;
        private float nextDumpSave;
        private CatalogBehaviour translatedCatalog;

        public static void Ensure()
        {
            if (instance != null) return;
            rootDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../RussianTranslation"));
            LoadConfig();
            LoadTables();
            GameObject go = new GameObject("RussianTranslation");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Translator>();
            Debug.Log("[RU] Русификатор " + Version + " загружен: " + exact.Count + " строк, " + templates.Count + " шаблонов");
        }

        // ---------------------------------------------------------------- загрузка

        private static void LoadConfig()
        {
            string path = Path.Combine(rootDir, "config.json");
            try
            {
                if (File.Exists(path))
                    config = JsonConvert.DeserializeObject<Config>(File.ReadAllText(path)) ?? new Config();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RU] config.json: " + e.Message);
            }
        }

        private static void LoadTables()
        {
            exact = new Dictionary<string, string>();
            exactLower = new Dictionary<string, string>();
            templates = new List<KeyValuePair<Regex, string>>();
            string dir = Path.Combine(rootDir, "translations");
            if (!Directory.Exists(dir))
            {
                Debug.LogWarning("[RU] Нет папки с переводом: " + dir);
                return;
            }
            string[] files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                Dictionary<string, string> data;
                try
                {
                    data = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(file));
                }
                catch (Exception e)
                {
                    Debug.LogError("[RU] Ошибка в файле " + Path.GetFileName(file) + ": " + e.Message);
                    continue;
                }
                if (data == null) continue;
                foreach (KeyValuePair<string, string> kv in data)
                    AddEntry(kv.Key, kv.Value);
            }
            SortTemplates();
        }

        // Более конкретные шаблоны (больше постоянного текста) проверяются первыми.
        private static void SortTemplates()
        {
            templates.Sort(delegate (KeyValuePair<Regex, string> a, KeyValuePair<Regex, string> b)
            {
                return LiteralLength(b.Key).CompareTo(LiteralLength(a.Key));
            });
        }

        private static int LiteralLength(Regex r)
        {
            return Regex.Replace(r.ToString(), "\\(\\?<p\\d>\\.\\+\\?\\)|\\\\", "").Length;
        }

        private static void AddEntry(string en, string ru)
        {
            if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(ru) || en.StartsWith("//")) return;
            if (placeholder.IsMatch(en))
            {
                string escaped = Regex.Escape(en).Replace("\\{", "{");
                string pattern = "^" + placeholder.Replace(escaped, "(?<p$1>.+?)") + "$";
                templates.Add(new KeyValuePair<Regex, string>(new Regex(pattern, RegexOptions.Singleline), ru));
                return;
            }
            AddExact(en, ru, true);
            // Многострочные описания игра иногда показывает в составе другого текста
            // (подсказка «название + описание»), поэтому запоминаем и построчные пары.
            if (en.IndexOf('\n') >= 0)
            {
                string[] enLines = en.Split('\n');
                string[] ruLines = ru.Split('\n');
                if (enLines.Length == ruLines.Length)
                    for (int i = 0; i < enLines.Length; i++)
                        AddExact(enLines[i].TrimEnd('\r'), ruLines[i].TrimEnd('\r'), false);
            }
        }

        private static void AddExact(string en, string ru, bool overwrite)
        {
            if (en.Length == 0 || ru.Length == 0 || !hasLetters.IsMatch(en)) return;
            if (!overwrite && exact.ContainsKey(en)) return;
            exact[en] = ru;
            string low = en.ToLowerInvariant();
            if (overwrite || !exactLower.ContainsKey(low)) exactLower[low] = ru;
            produced.Add(ru);
        }

        // ---------------------------------------------------------------- перевод

        /// <summary>Возвращает перевод строки или null, если переводить нечего.</summary>
        public static string Translate(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string r;
            if (cache.TryGetValue(s, out r)) return r;
            if (produced.Contains(s) || !hasLetters.IsMatch(s) || hasCyrillic.IsMatch(s))
            {
                cache[s] = null;
                return null;
            }
            r = TranslateBlock(s);
            if (r == s) r = null;
            if (cache.Count > 50000) cache.Clear();
            cache[s] = r;
            if (r != null) produced.Add(r);
            else if (config.CollectStrings && s.Length < 4000 && reportedMissing.Add(s))
            {
                missingList.Add(s);
                dumpDirty = true;
            }
            return r;
        }

        private static string TranslateBlock(string s)
        {
            string r = TranslateLine(s, 0);
            if (r != null) return r;
            if (s.IndexOf('\n') < 0) return null;
            string[] lines = s.Split('\n');
            bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                bool cr = line.EndsWith("\r");
                if (cr) line = line.Substring(0, line.Length - 1);
                string t = TranslateLine(line, 0);
                if (t != null) { any = true; line = t; }
                lines[i] = cr ? line + "\r" : line;
            }
            return any ? string.Join("\n", lines) : null;
        }

        private static string TranslateLine(string s, int depth)
        {
            if (depth > 5 || s.Length == 0) return null;
            string r;
            if (exact.TryGetValue(s, out r)) return r;
            // Многострочный текст разбирается построчно в TranslateBlock.
            if (!hasLetters.IsMatch(s) || s.IndexOf('\n') >= 0) return null;

            // Обрамляющие пробелы и теги: "<b> Brick </b>" -> переводим "Brick".
            Match m = wrapTags.Match(s);
            if (m.Success && (m.Groups[1].Length > 0 || m.Groups[3].Length > 0) && m.Groups[2].Length > 0)
            {
                string inner = TranslateLine(m.Groups[2].Value, depth + 1);
                if (inner != null) return m.Groups[1].Value + inner + m.Groups[3].Value;
            }

            // Без учёта регистра (сохраняем ВЕРХНИЙ регистр, если он был).
            if (exactLower.TryGetValue(s.ToLowerInvariant(), out r))
                return IsUpper(s) ? r.ToUpper() : r;

            // Шаблоны вида "Temperature: {0}".
            for (int i = 0; i < templates.Count; i++)
            {
                Match tm = templates[i].Key.Match(s);
                if (!tm.Success) continue;
                string result = templates[i].Value;
                for (int p = 0; p <= 9; p++)
                {
                    Group g = tm.Groups["p" + p];
                    if (g == null || !g.Success) continue;
                    string arg = TranslateLine(g.Value, depth + 1);
                    result = result.Replace("{" + p + "}", arg ?? g.Value);
                }
                return result;
            }

            // Хвостовая пунктуация: "Mass:" -> "Масса:".
            Match pm = trailingPunct.Match(s);
            if (pm.Success && pm.Groups[1].Length > 0)
            {
                string core = TranslateLine(pm.Groups[1].Value, depth + 1);
                if (core != null) return core + pm.Groups[2].Value;
            }
            return null;
        }

        private static bool IsUpper(string s)
        {
            int letters = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (!char.IsLetter(s[i])) continue;
                letters++;
                if (char.IsLower(s[i])) return false;
            }
            return letters > 1;
        }

        // ---------------------------------------------------------------- каталог предметов

        // Имена предметов/категорий — это идентификаторы (сохранения, контрапции), их не трогаем:
        // они переводятся только при отображении. Описания меняем прямо в данных.
        private void TranslateCatalog()
        {
            CatalogBehaviour cat = CatalogBehaviour.Main;
            if (cat == null || cat == translatedCatalog || cat.Catalog == null) return;
            translatedCatalog = cat;

            if (cat.Catalog.Categories != null)
            {
                foreach (Category c in cat.Catalog.Categories)
                {
                    if (c == null) continue;
                    Collect("category", c.name, "", c.Description);
                    string d = Translate(c.Description);
                    if (d != null) c.Description = d;
                }
            }
            if (cat.Catalog.Items != null)
            {
                foreach (SpawnableAsset a in cat.Catalog.Items)
                {
                    if (a == null) continue;
                    Collect("item", a.name, a.Category != null ? a.Category.name : "", a.Description);
                    string d = Translate(a.Description);
                    if (d != null) a.Description = d;
                }
            }
        }

        private static void Collect(string kind, string name, string category, string description)
        {
            if (!config.CollectStrings || name == null) return;
            string key = kind + ":" + name;
            if (catalogDump.ContainsKey(key) || hasCyrillic.IsMatch(description ?? "")) return;
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["kind"] = kind;
            d["name"] = name;
            d["category"] = category ?? "";
            d["description"] = description ?? "";
            catalogDump[key] = d;
            dumpDirty = true;
        }

        private static void SaveDump()
        {
            if (!config.CollectStrings || !dumpDirty) return;
            dumpDirty = false;
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["catalog"] = new List<Dictionary<string, string>>(catalogDump.Values);
            root["missing"] = missingList;
            try
            {
                Directory.CreateDirectory(rootDir);
                File.WriteAllText(Path.Combine(rootDir, "ru_dump.json"), JsonConvert.SerializeObject(root, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RU] ru_dump.json: " + e.Message);
            }
        }

        // ---------------------------------------------------------------- перехват текста

        private void OnEnable()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnApplicationQuit()
        {
            dumpDirty = dumpDirty || config.CollectStrings;
            SaveDump();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            nextFontCheck = 0f;
            nextSweep = 0f;
            nextCatalogCheck = 0f;
            skipCache.Clear();
            StartCoroutine(SweepNextFrame());
        }

        private System.Collections.IEnumerator SweepNextFrame()
        {
            yield return null;
            EnsureFonts();
            SweepAll(true);
        }

        private void OnTextChanged(UnityEngine.Object obj)
        {
            if (inHandler) return;
            TMP_Text t = obj as TMP_Text;
            if (t == null) return;
            inHandler = true;
            try
            {
                // Меняем текст сразу и перестраиваем меш, чтобы английский не мелькал.
                if (ShouldSkip(t)) return;
                string r = Translate(t.text);
                if (r == null) return;
                t.text = r;
                t.ForceMeshUpdate();
            }
            catch (Exception)
            {
                pending.Add(t);
            }
            finally
            {
                inHandler = false;
            }
        }

        private void LateUpdate()
        {
            if (pending.Count > 0)
            {
                TMP_Text[] list = new TMP_Text[pending.Count];
                pending.CopyTo(list);
                pending.Clear();
                for (int i = 0; i < list.Length; i++)
                    if (list[i] != null) Apply(list[i]);
            }

            float now = Time.unscaledTime;
            if (now >= nextFontCheck)
            {
                nextFontCheck = now + 5f;
                EnsureFonts();
            }
            if (now >= nextCatalogCheck)
            {
                nextCatalogCheck = now + 2f;
                TranslateCatalog();
            }
            if (now >= nextSweep)
            {
                nextSweep = now + 1f;
                SweepAll(false);
            }
            if (now >= nextDumpSave)
            {
                nextDumpSave = now + 10f;
                SaveDump();
            }
        }

        private void SweepAll(bool includeInactive)
        {
            TMP_Text[] tmps = includeInactive ? Resources.FindObjectsOfTypeAll<TMP_Text>() : FindObjectsOfType<TMP_Text>();
            for (int i = 0; i < tmps.Length; i++)
            {
                TMP_Text t = tmps[i];
                if (t == null || !t.gameObject.scene.IsValid()) continue;
                Apply(t);
            }
            Text[] texts = includeInactive ? Resources.FindObjectsOfTypeAll<Text>() : FindObjectsOfType<Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                Text t = texts[i];
                if (t == null || !t.gameObject.scene.IsValid() || ShouldSkip(t)) continue;
                string r = Translate(t.text);
                if (r != null) t.text = r;
            }
        }

        private void Apply(TMP_Text t)
        {
            if (ShouldSkip(t)) return;
            string r = Translate(t.text);
            if (r != null) t.text = r;
        }

        private bool ShouldSkip(Component c)
        {
            int id = c.GetInstanceID();
            bool skip;
            if (skipCache.TryGetValue(id, out skip)) return skip;
            skip = false;
            // Не трогаем поля ввода — там текст пользователя.
            TMP_InputField tin = c.GetComponentInParent<TMP_InputField>();
            if (tin != null && tin.textComponent == c) skip = true;
            InputField uin = c.GetComponentInParent<InputField>();
            if (uin != null && uin.textComponent == c) skip = true;
            if (skipCache.Count > 20000) skipCache.Clear();
            skipCache[id] = skip;
            return skip;
        }

        // ---------------------------------------------------------------- шрифты

        private void EnsureFonts()
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                TMP_FontAsset fa = fonts[i];
                if (fa == null || fa == cyrillicFallback) continue;
                if (!patchedFonts.Add(fa.GetInstanceID())) continue;
                try
                {
                    if (fa.HasCharacter('Ж', true, true) && fa.HasCharacter('ё', true, true)) continue;
                    TMP_FontAsset fb = GetFallback();
                    if (fb == null) return;
                    if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!fa.fallbackFontAssetTable.Contains(fb)) fa.fallbackFontAssetTable.Add(fb);
                    Debug.Log("[RU] Добавлена кириллица в шрифт " + fa.name);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[RU] Шрифт " + fa.name + ": " + e.Message);
                }
            }
        }

        private TMP_FontAsset GetFallback()
        {
            if (cyrillicFallback != null) return cyrillicFallback;
            Font os = Font.CreateDynamicFontFromOSFont(config.FallbackFonts, 64);
            if (os == null) return null;
            cyrillicFallback = TMP_FontAsset.CreateFontAsset(os);
            if (cyrillicFallback == null) return null;
            cyrillicFallback.name = "RU Cyrillic fallback";
            DontDestroyOnLoad(cyrillicFallback);
            List<TMP_FontAsset> global = TMP_Settings.fallbackFontAssets;
            if (global != null && !global.Contains(cyrillicFallback)) global.Add(cyrillicFallback);
            return cyrillicFallback;
        }
    }
}
