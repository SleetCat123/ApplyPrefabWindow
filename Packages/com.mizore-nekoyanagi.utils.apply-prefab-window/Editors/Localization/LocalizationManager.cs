using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab.Localization
{
    /// <summary>
    /// 多言語対応マネージャー
    /// JSON形式の言語ファイルから翻訳を読み込み、提供する
    /// </summary>
    public static class LocalizationManager
    {
        #region フィールド
        private static Dictionary<string, string> currentLanguageData;
        private static SystemLanguage currentLanguage = SystemLanguage.Japanese;
        private const string PREFS_KEY = "MizoreApplyPrefabWindow_Language";
        private static bool isInitialized = false;
        private static bool isInitializing = false;
        private static string cachedLanguagesDirectory = null;
        #endregion

        #region 初期化
        /// <summary>
        /// 初期化処理（コンパイル後に呼ばれる）
        /// </summary>
        [InitializeOnLoadMethod]
        private static void OnLoad()
        {
            EditorApplication.delayCall += DelayedInitialize;
        }

        /// <summary>
        /// 遅延初期化（AssetDatabaseの準備完了後に実行）
        /// </summary>
        private static void DelayedInitialize()
        {
            if (isInitialized || isInitializing) return;
            Initialize();
        }

        /// <summary>
        /// 初期化処理
        /// </summary>
        private static void Initialize()
        {
            if (isInitialized || isInitializing) return;
            isInitializing = true;

            try
            {
                LoadLanguagePreference();
                LoadLanguageData(currentLanguage);
                isInitialized = true;
            }
            finally
            {
                isInitializing = false;
            }
        }

        /// <summary>
        /// EditorPrefsから言語設定を読み込み
        /// </summary>
        private static void LoadLanguagePreference()
        {
            if (EditorPrefs.HasKey(PREFS_KEY))
            {
                string languageCode = EditorPrefs.GetString(PREFS_KEY, "ja");
                currentLanguage = GetLanguageFromCode(languageCode);
            }
            else
            {
                currentLanguage = SystemLanguage.Japanese;
            }
        }

        /// <summary>
        /// 言語データを読み込み
        /// 言語フォルダ内の全JSONファイルをマージして読み込む
        /// </summary>
        private static void LoadLanguageData(SystemLanguage language)
        {
            string languageCode = GetLanguageCode(language);
            string languageFilesDir = GetLanguageFilesDirectory();

            if (string.IsNullOrEmpty(languageFilesDir))
            {
                Debug.LogError($"[LocalizationManager] Language files directory not found!");
                currentLanguageData = new Dictionary<string, string>();
                return;
            }

            string langFolderPath = Path.Combine(languageFilesDir, languageCode);
            var mergedData = LoadLanguageFolder(langFolderPath);

            if (mergedData == null || mergedData.Count == 0)
            {
                string singleFilePath = Path.Combine(languageFilesDir, $"{languageCode}.json");
                if (File.Exists(singleFilePath))
                {
                    try
                    {
                        string jsonContent = File.ReadAllText(singleFilePath);
                        mergedData = SimpleJsonParser.Parse(jsonContent);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[LocalizationManager] Failed to parse language file: {ex.Message}");
                        mergedData = new Dictionary<string, string>();
                    }
                }
            }

            if ((mergedData == null || mergedData.Count == 0) && languageCode != "ja")
            {
                Debug.LogWarning($"[LocalizationManager] Language '{languageCode}' not found. Falling back to Japanese.");
                string jaFolderPath = Path.Combine(languageFilesDir, "ja");
                mergedData = LoadLanguageFolder(jaFolderPath);

                if (mergedData == null || mergedData.Count == 0)
                {
                    string jaSingleFilePath = Path.Combine(languageFilesDir, "ja.json");
                    if (File.Exists(jaSingleFilePath))
                    {
                        try
                        {
                            string jsonContent = File.ReadAllText(jaSingleFilePath);
                            mergedData = SimpleJsonParser.Parse(jsonContent);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogError($"[LocalizationManager] Failed to parse fallback language file: {ex.Message}");
                        }
                    }
                }
            }

            currentLanguageData = mergedData ?? new Dictionary<string, string>();
        }

        /// <summary>
        /// 言語フォルダ内の全JSONファイルを読み込んでマージ
        /// </summary>
        private static Dictionary<string, string> LoadLanguageFolder(string folderPath)
        {
            var result = new Dictionary<string, string>();

            if (!Directory.Exists(folderPath))
            {
                return result;
            }

            string[] jsonFiles = Directory.GetFiles(folderPath, "*.json");

            foreach (string filePath in jsonFiles)
            {
                try
                {
                    string jsonContent = File.ReadAllText(filePath);
                    var parsed = SimpleJsonParser.Parse(jsonContent);
                    foreach (var kvp in parsed)
                    {
                        result[kvp.Key] = kvp.Value;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LocalizationManager] Failed to parse {filePath}: {ex.Message}");
                }
            }

            return result;
        }

        /// <summary>
        /// 言語ファイルのディレクトリパスを取得
        /// </summary>
        private static string GetLanguageFilesDirectory()
        {
            if (cachedLanguagesDirectory != null && Directory.Exists(cachedLanguagesDirectory))
            {
                return cachedLanguagesDirectory;
            }

            var scriptGuids = AssetDatabase.FindAssets($"t:MonoScript {nameof(LocalizationManager)}");
            foreach (string guid in scriptGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!assetPath.EndsWith($"{nameof(LocalizationManager)}.cs")) continue;
                if (!assetPath.Contains("apply-prefab-window")) continue;

                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                string fullScriptPath = Path.Combine(projectRoot, assetPath);
                string localizationDir = Path.GetDirectoryName(fullScriptPath);
                string languagesDir = Path.Combine(localizationDir, "Languages");

                if (Directory.Exists(languagesDir))
                {
                    cachedLanguagesDirectory = languagesDir;
                    return languagesDir;
                }
            }

            return null;
        }
        #endregion

        #region 公開API
        /// <summary>
        /// 翻訳テキストを取得
        /// </summary>
        public static string Get(string key, params object[] args)
        {
            if (!isInitialized || currentLanguageData == null || currentLanguageData.Count == 0)
            {
                if (!isInitializing)
                {
                    isInitialized = false;
                    Initialize();
                }
            }

            if (currentLanguageData == null || !currentLanguageData.TryGetValue(key, out string value))
            {
                return key;
            }

            try
            {
                return args.Length > 0 ? string.Format(value, args) : value;
            }
            catch (FormatException ex)
            {
                Debug.LogWarning($"[LocalizationManager] Format error for key '{key}': {ex.Message}");
                return value;
            }
        }

        /// <summary>
        /// 翻訳テキストを取得（簡潔なエイリアス）
        /// </summary>
        public static string L(string key, params object[] args) => Get(key, args);

        /// <summary>
        /// 言語を設定
        /// </summary>
        public static void SetLanguage(SystemLanguage language)
        {
            if (currentLanguage == language) return;

            currentLanguage = language;
            EditorPrefs.SetString(PREFS_KEY, GetLanguageCode(language));
            LoadLanguageData(language);
            RepaintAllWindows();
        }

        /// <summary>
        /// 現在の言語
        /// </summary>
        public static SystemLanguage CurrentLanguage
        {
            get
            {
                if (!isInitialized || currentLanguageData == null || currentLanguageData.Count == 0)
                {
                    if (!isInitializing)
                    {
                        isInitialized = false;
                        Initialize();
                    }
                }
                return currentLanguage;
            }
        }

        /// <summary>
        /// 利用可能な言語一覧
        /// </summary>
        public static SystemLanguage[] AvailableLanguages => new SystemLanguage[]
        {
            SystemLanguage.Japanese,
            SystemLanguage.English,
            SystemLanguage.Korean,
            SystemLanguage.ChineseSimplified,
            SystemLanguage.ChineseTraditional
        };
        #endregion

        #region 内部ヘルパー
        private static string GetLanguageCode(SystemLanguage language)
        {
            switch (language)
            {
                case SystemLanguage.Japanese: return "ja";
                case SystemLanguage.English: return "en";
                case SystemLanguage.Korean: return "ko";
                case SystemLanguage.ChineseSimplified: return "zh-CN";
                case SystemLanguage.ChineseTraditional: return "zh-TW";
                default: return "ja";
            }
        }

        private static SystemLanguage GetLanguageFromCode(string code)
        {
            switch (code)
            {
                case "ja": return SystemLanguage.Japanese;
                case "en": return SystemLanguage.English;
                case "ko": return SystemLanguage.Korean;
                case "zh-CN": return SystemLanguage.ChineseSimplified;
                case "zh-TW": return SystemLanguage.ChineseTraditional;
                default: return SystemLanguage.Japanese;
            }
        }

        private static void RepaintAllWindows()
        {
            var windows = Resources.FindObjectsOfTypeAll<EditorWindow>();
            foreach (var window in windows)
            {
                window.Repaint();
            }
        }
        #endregion
    }
}
