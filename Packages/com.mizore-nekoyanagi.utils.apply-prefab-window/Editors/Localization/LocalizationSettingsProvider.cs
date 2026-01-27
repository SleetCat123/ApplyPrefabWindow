using UnityEditor;
using UnityEngine;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab.Localization
{
    /// <summary>
    /// 多言語設定のPreferencesプロバイダー
    /// </summary>
    public class LocalizationSettingsProvider
    {
        [SettingsProvider]
        public static SettingsProvider CreateProvider()
        {
            var provider = new SettingsProvider("Preferences/Mizore Apply Prefab Window/Localization", SettingsScope.User)
            {
                label = "Localization",
                guiHandler = (searchContext) =>
                {
                    DrawSettings();
                }
            };

            return provider;
        }

        private static void DrawSettings()
        {
            EditorGUILayout.Space(8);

            EditorGUILayout.LabelField("言語設定 / Language Settings", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUILayout.HelpBox(
                "Select your preferred language for the Apply Prefab Window.\n" +
                "Apply Prefab Windowで使用する言語を選択してください。",
                MessageType.Info
            );

            EditorGUILayout.Space(8);

            SystemLanguage currentLanguage = LocalizationManager.CurrentLanguage;

            SystemLanguage newLanguage = (SystemLanguage)EditorGUILayout.EnumPopup(
                "Language / 言語",
                currentLanguage
            );

            if (newLanguage != currentLanguage)
            {
                LocalizationManager.SetLanguage(newLanguage);
                EditorGUILayout.HelpBox(
                    "Language changed. All open windows have been refreshed.\n" +
                    "言語が変更されました。開いているすべてのウィンドウが更新されました。",
                    MessageType.Info
                );
            }

            EditorGUILayout.Space(8);

            EditorGUILayout.LabelField("Available Languages / 利用可能な言語", EditorStyles.boldLabel);
            foreach (var lang in LocalizationManager.AvailableLanguages)
            {
                string langName = GetLanguageName(lang);
                EditorGUILayout.LabelField($"  • {langName}");
            }
        }

        private static string GetLanguageName(SystemLanguage language)
        {
            switch (language)
            {
                case SystemLanguage.Japanese: return "日本語 (Japanese)";
                case SystemLanguage.English: return "English (英語)";
                case SystemLanguage.Korean: return "한국어 (Korean)";
                case SystemLanguage.ChineseSimplified: return "简体中文 (Simplified Chinese)";
                case SystemLanguage.ChineseTraditional: return "繁體中文 (Traditional Chinese)";
                default: return language.ToString();
            }
        }
    }
}
