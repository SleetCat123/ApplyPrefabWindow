#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    /// <summary>
    /// Prefab階層の1レイヤーを表す構造体
    /// </summary>
    internal struct PrefabHierarchyLayer {
        public GameObject prefabAsset;
        public string path;
        public PrefabAssetType type;

        public PrefabHierarchyLayer(GameObject prefab, string assetPath, PrefabAssetType assetType) {
            prefabAsset = prefab;
            path = assetPath;
            type = assetType;
        }
    }

    /// <summary>
    /// ApplyPrefabWindow用のstaticユーティリティ
    /// </summary>
    internal static class PrefabWindowUtility {
        // UIカラー定数
        public static readonly Color SEPARATOR_COLOR = new Color(0.5f, 0.5f, 0.5f, 1);

        /// <summary>
        /// BlendShapeプロパティパスを解析するための正規表現
        /// </summary>
        public static readonly Regex BlendShapeRegex = new Regex(@"m_BlendShapeWeights.Array.data\[(\d+)\]");

        /// <summary>
        /// tがrootの子孫（または自身）かどうかを判定
        /// </summary>
        public static bool IsRecursiveChild(Transform root, Transform t) {
            if (root == t) {
                return true;
            }
            Transform temp = t;
            while (temp != null) {
                temp = temp.parent;
                if (temp == root) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 区切り線を描画
        /// </summary>
        public static void DrawSeparator(float height = 1) {
            var rect = EditorGUILayout.GetControlRect(GUILayout.Height(10));
            rect = EditorGUI.IndentedRect(rect);
            rect.y += rect.height / 2 - height / 2;
            rect.height = height;
            EditorGUI.DrawRect(rect, SEPARATOR_COLOR);
        }

        /// <summary>
        /// Prefab Variantの継承チェーンを取得（ルートから現在のPrefabまで）
        /// </summary>
        /// <param name="prefabAsset">対象のPrefabアセット</param>
        /// <returns>継承チェーン（ルートが先頭、現在のPrefabが末尾）</returns>
        public static List<PrefabHierarchyLayer> GetPrefabHierarchy(GameObject prefabAsset) {
            var hierarchy = new List<PrefabHierarchyLayer>();
            if (prefabAsset == null) {
                return hierarchy;
            }

            var current = prefabAsset;
            while (current != null) {
                var path = AssetDatabase.GetAssetPath(current);
                var type = PrefabUtility.GetPrefabAssetType(current);
                hierarchy.Add(new PrefabHierarchyLayer(current, path, type));

                var parent = PrefabUtility.GetCorrespondingObjectFromSource(current);
                if (parent == current) {
                    break;
                }
                current = parent;
            }
            hierarchy.Reverse();
            return hierarchy;
        }

        /// <summary>
        /// PrefabAssetTypeを短い表示名に変換
        /// </summary>
        public static string GetPrefabTypeShortName(PrefabAssetType type) {
            switch (type) {
                case PrefabAssetType.Regular:
                    return "Prefab";
                case PrefabAssetType.Variant:
                    return "Variant";
                case PrefabAssetType.Model:
                    return "Model";
                case PrefabAssetType.MissingAsset:
                    return "Missing";
                default:
                    return type.ToString();
            }
        }

        /// <summary>
        /// PropertyModificationをターゲットオブジェクトごとにグループ化
        /// </summary>
        public static Dictionary<Object, List<PropertyModification>> GroupPropertyModificationsByTarget(PropertyModification[] modifications) {
            var result = new Dictionary<Object, List<PropertyModification>>();
            if (modifications == null) return result;

            foreach (var item in modifications) {
                if (item.target == null) continue;

                if (!result.TryGetValue(item.target, out var list)) {
                    list = new List<PropertyModification>();
                    result.Add(item.target, list);
                }
                list.Add(item);
            }
            return result;
        }

        /// <summary>
        /// コンポーネントリストから重複する型を排除し、型名でソート
        /// </summary>
        public static List<Component> GetUniqueComponentTypesSorted(IEnumerable<Component> components) {
            var seenTypes = new HashSet<System.Type>();
            var result = new List<Component>();
            foreach (var item in components) {
                if (item == null) continue;
                if (seenTypes.Add(item.GetType())) {
                    result.Add(item);
                }
            }
            result.Sort((a, b) => string.Compare(a.GetType().Name, b.GetType().Name, System.StringComparison.Ordinal));
            return result;
        }

        /// <summary>
        /// ObjectOverrideでPrefabアセットと同じ値を持つプロパティを取得
        /// </summary>
        public static List<SerializedProperty> GetSameValueProperties(
            ObjectOverride componentOverride,
            Dictionary<Object, List<PropertyModification>> propertyModifications) {
            if (componentOverride == null) return null;

            var original = componentOverride.GetAssetObject();
            if (!propertyModifications.TryGetValue(original, out var list)) {
                return null;
            }

            var sameValues = new List<SerializedProperty>();
            var instanceSerializedObject = new SerializedObject(componentOverride.instanceObject);
            var assetSerializedObject = new SerializedObject(original);

            foreach (var item in list) {
                var instanceProp = instanceSerializedObject.FindProperty(item.propertyPath);
                var assetProp = assetSerializedObject.FindProperty(item.propertyPath);
                if (instanceProp == null || assetProp == null) continue;

                if (SerializedProperty.DataEquals(instanceProp, assetProp)) {
                    sameValues.Add(instanceProp);
                }
            }
            return sameValues;
        }
    }
}

#endif
