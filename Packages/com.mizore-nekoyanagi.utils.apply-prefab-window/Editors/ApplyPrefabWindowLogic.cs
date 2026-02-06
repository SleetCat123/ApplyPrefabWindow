#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    /// <summary>
    /// ApplyPrefabWindowのロジック処理を担当するクラス
    /// </summary>
    internal class ApplyPrefabWindowLogic {
        // 選択状態
        public GameObject SelectedObj { get; private set; }
        public GameObject RootObj { get; private set; }
        public PrefabAssetType PrefabType { get; private set; }
        public string PrefabTypeStr { get; private set; }
        public string PrefabFilePath { get; private set; }
        public GameObject PrefabFileAsset { get; private set; }
        public List<PrefabHierarchyLayer> PrefabHierarchy { get; private set; } = new List<PrefabHierarchyLayer>();
        public bool IsOverwritable { get; private set; }

        // Apply対象Prefab選択（Variant継承チェーンから選択可能）
        public int SelectedApplyTargetIndex { get; set; } = -1;
        public string SelectedApplyTargetPath =>
            (SelectedApplyTargetIndex >= 0 && SelectedApplyTargetIndex < PrefabHierarchy.Count)
                ? PrefabHierarchy[SelectedApplyTargetIndex].path
                : PrefabFilePath;
        public GameObject SelectedApplyTargetAsset =>
            (SelectedApplyTargetIndex >= 0 && SelectedApplyTargetIndex < PrefabHierarchy.Count)
                ? PrefabHierarchy[SelectedApplyTargetIndex].prefabAsset
                : PrefabFileAsset;
        // 有効なApply対象が選択されているか（全てModel型の場合はfalse）
        public bool HasValidApplyTarget => SelectedApplyTargetIndex >= 0 && IsOverwritable;

        // フィルター設定
        public bool AddGameObjects = true;
        public bool AddComponents = true;
        public bool RemoveComponents = true;
        public bool ObjectOverrides = true;
        public bool ComponentOverrides = true;
#if UNITY_2022_1_OR_NEWER
        public bool RemoveGameObjects = true;
#endif

        // 確認ダイアログ設定
        public bool ConfirmWhenApply = true;
        public bool ConfirmWhenRevert = true;

        // ログ
        public List<string> Log { get; } = new List<string>();

        // コンポーネントフィルター
        public List<Component> FirstComponents { get; } = new List<Component>();
        public HashSet<string> IgnoreComponents { get; } = new HashSet<string>();

        // 変更リスト（IEnumerableで保持）
        IEnumerable<AddedGameObject> addedObjectsList = new List<AddedGameObject>();
        IEnumerable<AddedComponent> addedComponentsList = new List<AddedComponent>();
        IEnumerable<RemovedComponent> removedComponentsList = new List<RemovedComponent>();
        IEnumerable<ObjectOverride> objectsOverridesList = new List<ObjectOverride>();
        IEnumerable<ObjectOverride> componentsOverridesList = new List<ObjectOverride>();
#if UNITY_2022_1_OR_NEWER
        IEnumerable<RemovedGameObject> removedObjectsList = new List<RemovedGameObject>();
#endif

        // キャッシング用フィールド
        GameObject cachedRootObj;
        GameObject cachedSelectedObj;
        Dictionary<Object, SerializedObject> serializedObjectCache = new Dictionary<Object, SerializedObject>();
        Dictionary<Object, Texture> iconCache = new Dictionary<Object, Texture>();

        // リストキャッシュ
        List<AddedGameObject> cachedAddedGameObjects;
        List<AddedComponent> cachedAddedComponents;
        List<RemovedComponent> cachedRemovedComponents;
        List<ObjectOverride> cachedObjectOverrides;
        List<ObjectOverride> cachedComponentOverrides;
#if UNITY_2022_1_OR_NEWER
        List<RemovedGameObject> cachedRemovedGameObjects;
#endif

        // PropertyModifications
        public Dictionary<Object, List<PropertyModification>> PropertyModifications { get; private set; }
            = new Dictionary<Object, List<PropertyModification>>();

        // グループ化結果のキャッシュ
        public class GroupedPropertyData {
            public Dictionary<string, List<string>> topLevelGroups;
            public Dictionary<string, List<PropertyModification>> relatedModsCache;
            public Dictionary<string, bool> sameValueCache;
        }
        Dictionary<Object, GroupedPropertyData> groupedPropertyCache = new Dictionary<Object, GroupedPropertyData>();

        // FindPropertyキャッシュ
        Dictionary<(Object, string), SerializedProperty> propertyCache = new Dictionary<(Object, string), SerializedProperty>();

        // 子プロパティサフィックス
        static readonly string[] ChildSuffixes = new[] { ".x", ".y", ".z", ".w", ".r", ".g", ".b", ".a",
            ".Array.size", ".Array.data[" };

        public enum ModifyMode {
            Apply, Revert, RevertSameValue
        }

        /// <summary>
        /// 選択オブジェクトを更新
        /// </summary>
        public bool UpdateSelection(GameObject newSelectedObj) {
            var prev = SelectedObj;
            SelectedObj = newSelectedObj;
            if (prev != SelectedObj) {
                if (SelectedObj != null) {
                    RootObj = PrefabUtility.GetNearestPrefabInstanceRoot(SelectedObj);
                }
                SelectedApplyTargetIndex = -1;
                UpdateModifiedList();
                return true;
            }
            return false;
        }

        /// <summary>
        /// 変更リストをクリア
        /// </summary>
        public void ClearModifiedList() {
            FirstComponents.Clear();
            addedObjectsList = new List<AddedGameObject>();
            addedComponentsList = new List<AddedComponent>();
            removedComponentsList = new List<RemovedComponent>();
            objectsOverridesList = new List<ObjectOverride>();
            componentsOverridesList = new List<ObjectOverride>();
#if UNITY_2022_1_OR_NEWER
            removedObjectsList = new List<RemovedGameObject>();
#endif
            PropertyModifications.Clear();
            ClearCache();
        }

        /// <summary>
        /// キャッシュをクリア
        /// </summary>
        public void ClearCache() {
            serializedObjectCache.Clear();
            iconCache.Clear();
            groupedPropertyCache.Clear();
            propertyCache.Clear();
            cachedAddedGameObjects = null;
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedObjectOverrides = null;
            cachedComponentOverrides = null;
#if UNITY_2022_1_OR_NEWER
            cachedRemovedGameObjects = null;
#endif
        }

        /// <summary>
        /// フィルター付きリストキャッシュをクリア
        /// </summary>
        public void ClearFilteredListCache() {
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedComponentOverrides = null;
        }

        /// <summary>
        /// 変更リストを更新
        /// </summary>
        public void UpdateModifiedList() {
            if (EditorApplication.isPlaying) {
                ClearModifiedList();
                return;
            }
            if (SelectedObj == null || RootObj == null) {
                ClearModifiedList();
                return;
            }

            // オブジェクトが変更された場合はキャッシュをクリア
            if (cachedRootObj != RootObj || cachedSelectedObj != SelectedObj) {
                ClearCache();
                cachedRootObj = RootObj;
                cachedSelectedObj = SelectedObj;
            }

            PrefabType = PrefabUtility.GetPrefabAssetType(RootObj);
            PrefabTypeStr = PrefabType.ToString();
            PrefabFilePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(RootObj);
            PrefabFileAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFilePath);
            PrefabHierarchy = PrefabWindowUtility.GetPrefabHierarchy(PrefabFileAsset);
            IsOverwritable = PrefabType == PrefabAssetType.Variant || PrefabType == PrefabAssetType.Regular;

            // Apply対象のデフォルト値設定（最も子に近い非Model型Prefab）
            if (SelectedApplyTargetIndex < 0 || SelectedApplyTargetIndex >= PrefabHierarchy.Count ||
                PrefabHierarchy[SelectedApplyTargetIndex].type == PrefabAssetType.Model) {
                // 最も子に近いPrefabから順に、Model型でない最初のPrefabを選択
                SelectedApplyTargetIndex = -1;
                for (int i = PrefabHierarchy.Count - 1; i >= 0; i--) {
                    if (PrefabHierarchy[i].type != PrefabAssetType.Model) {
                        SelectedApplyTargetIndex = i;
                        break;
                    }
                }
            }

            if (AddGameObjects) {
                addedObjectsList = PrefabUtility.GetAddedGameObjects(RootObj);
                addedObjectsList = addedObjectsList.Where(v => PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, v.instanceGameObject.transform));
            }

            var modifiedComponents = new List<Component>();
            if (AddComponents) {
                addedComponentsList = PrefabUtility.GetAddedComponents(RootObj);
                addedComponentsList = addedComponentsList.Where(v => v.instanceComponent != null && PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, v.instanceComponent.transform));
                modifiedComponents.AddRange(addedComponentsList.Select(v => v.instanceComponent));
            }

#if UNITY_2022_1_OR_NEWER
            if (RemoveGameObjects) {
                removedObjectsList = PrefabUtility.GetRemovedGameObjects(RootObj);
                removedObjectsList = removedObjectsList.Where(v => PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, v.parentOfRemovedGameObjectInInstance.transform));
            }
#endif

            if (RemoveComponents) {
                removedComponentsList = PrefabUtility.GetRemovedComponents(RootObj);
                removedComponentsList = removedComponentsList.Where(v => PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, v.containingInstanceGameObject.transform));
                modifiedComponents.AddRange(removedComponentsList.Select(v => v.assetComponent));
            }

            if (ObjectOverrides || ComponentOverrides) {
                var list = PrefabUtility.GetObjectOverrides(RootObj);
                if (ObjectOverrides) {
                    objectsOverridesList = list.Where(v => v.instanceObject is GameObject);
                    objectsOverridesList = objectsOverridesList.Where(v => PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, (v.instanceObject as GameObject).transform));
                }
                if (ComponentOverrides) {
                    componentsOverridesList = list.Where(v => v.instanceObject is Component);
                    componentsOverridesList = componentsOverridesList.Where(v => PrefabWindowUtility.IsRecursiveChild(SelectedObj.transform, (v.instanceObject as Component).transform));
                    modifiedComponents.AddRange(componentsOverridesList.Select(v => v.instanceObject as Component));
                }
            }

            var modifications = PrefabUtility.GetPropertyModifications(RootObj);
            PropertyModifications = PrefabWindowUtility.GroupPropertyModificationsByTarget(modifications);
            FirstComponents.Clear();
            FirstComponents.AddRange(PrefabWindowUtility.GetUniqueComponentTypesSorted(modifiedComponents));

            // リストキャッシュをクリア
            cachedAddedGameObjects = null;
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedObjectOverrides = null;
            cachedComponentOverrides = null;
#if UNITY_2022_1_OR_NEWER
            cachedRemovedGameObjects = null;
#endif
        }

        #region キャッシュ付きリスト取得
        public List<AddedGameObject> GetCachedAddedGameObjects() {
            if (cachedAddedGameObjects == null) {
                cachedAddedGameObjects = addedObjectsList.ToList();
            }
            return cachedAddedGameObjects;
        }

        public List<AddedComponent> GetCachedAddedComponents() {
            if (cachedAddedComponents == null) {
                cachedAddedComponents = addedComponentsList.Where(v => !IgnoreComponents.Contains(v.instanceComponent.GetType().Name)).ToList();
            }
            return cachedAddedComponents;
        }

        public List<RemovedComponent> GetCachedRemovedComponents() {
            if (cachedRemovedComponents == null) {
                cachedRemovedComponents = removedComponentsList.Where(v => !IgnoreComponents.Contains(v.assetComponent.GetType().Name)).ToList();
            }
            return cachedRemovedComponents;
        }

        public List<ObjectOverride> GetCachedObjectOverrides() {
            if (cachedObjectOverrides == null) {
                cachedObjectOverrides = objectsOverridesList.ToList();
            }
            return cachedObjectOverrides;
        }

        public List<ObjectOverride> GetCachedComponentOverrides() {
            if (cachedComponentOverrides == null) {
                cachedComponentOverrides = componentsOverridesList.Where(v => !IgnoreComponents.Contains(v.instanceObject.GetType().Name)).ToList();
            }
            return cachedComponentOverrides;
        }

#if UNITY_2022_1_OR_NEWER
        public List<RemovedGameObject> GetCachedRemovedGameObjects() {
            if (cachedRemovedGameObjects == null) {
                cachedRemovedGameObjects = removedObjectsList.ToList();
            }
            return cachedRemovedGameObjects;
        }
#endif
        #endregion

        #region SerializedObject/Property キャッシュ
        public SerializedObject GetCachedSerializedObject(Object obj) {
            if (obj == null) return null;
            if (!serializedObjectCache.TryGetValue(obj, out var cached)) {
                cached = new SerializedObject(obj);
                serializedObjectCache[obj] = cached;
            } else {
                cached.Update();
            }
            return cached;
        }

        public SerializedProperty GetCachedProperty(SerializedObject so, string propertyPath) {
            if (so == null || string.IsNullOrEmpty(propertyPath)) return null;
            var key = (so.targetObject, propertyPath);
            if (propertyCache.TryGetValue(key, out var cached)) {
                return cached;
            }
            var prop = so.FindProperty(propertyPath);
            propertyCache[key] = prop;
            return prop;
        }

        public Texture GetCachedIcon(Object obj) {
            if (obj == null) return null;
            if (iconCache.TryGetValue(obj, out var cached)) {
                return cached;
            }
            var icon = AssetPreview.GetMiniThumbnail(obj);
            iconCache[obj] = icon;
            return icon;
        }
        #endregion

        #region Prefab操作
        public void ModifyPrefab(ModifyMode mode) {
            switch (mode) {
                case ModifyMode.Apply:
                    Debug.Log("Apply Target: " + SelectedApplyTargetPath);
                    Log.Add("Apply Start: " + SelectedObj);
                    Log.Add("Apply Target: " + SelectedApplyTargetPath);
                    break;
                case ModifyMode.Revert:
                    Log.Add("Revert Start: " + SelectedObj);
                    break;
                case ModifyMode.RevertSameValue:
                    Log.Add("Revert Same Value Start: " + SelectedObj);
                    break;
            }

            UpdateModifiedList();

            // 遅延評価のIEnumerableをマテリアライズしてから反復する
            // Apply/Revert操作がPrefab構造を変更するため、遅延クエリのまま反復すると
            // 未評価の要素でMissingReferenceExceptionが発生する可能性がある
            var materializedAddedObjects = addedObjectsList.ToList();
            var materializedAddedComponents = addedComponentsList.ToList();
            var materializedRemovedComponents = removedComponentsList.ToList();
            var materializedObjectOverrides = objectsOverridesList.ToList();
            var materializedComponentOverrides = componentsOverridesList.ToList();
#if UNITY_2022_1_OR_NEWER
            var materializedRemovedObjects = removedObjectsList.ToList();
#endif

            if (AddGameObjects && mode != ModifyMode.RevertSameValue) {
                Log.Add("- AddGameObjects");
                foreach (var item in materializedAddedObjects) {
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.instanceGameObject.ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.instanceGameObject.ToString());
                            item.Revert();
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }

            if (AddComponents && mode != ModifyMode.RevertSameValue) {
                Log.Add("- AddComponents");
                foreach (var item in materializedAddedComponents) {
                    if (IgnoreComponents.Contains(item.instanceComponent.GetType().Name)) continue;
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.instanceComponent.GetType().ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.instanceComponent.GetType().ToString());
                            item.Revert();
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }

#if UNITY_2022_1_OR_NEWER
            if (RemoveGameObjects && mode != ModifyMode.RevertSameValue) {
                Log.Add("- RemoveGameObjects");
                foreach (var item in materializedRemovedObjects) {
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.parentOfRemovedGameObjectInInstance.ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.parentOfRemovedGameObjectInInstance.ToString());
                            item.Revert();
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }
#endif

            if (RemoveComponents && mode != ModifyMode.RevertSameValue) {
                Log.Add("- RemoveComponents");
                foreach (var item in materializedRemovedComponents) {
                    if (IgnoreComponents.Contains(item.assetComponent.GetType().Name)) continue;
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.assetComponent.GetType().ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.assetComponent.GetType().ToString());
                            item.Revert();
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }

            if (ObjectOverrides) {
                Log.Add("- ObjectOverrides");
                foreach (var item in materializedObjectOverrides) {
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.instanceObject.ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.instanceObject.ToString());
                            item.Revert();
                            break;
                        case ModifyMode.RevertSameValue:
                            bool wasReverted = RevertSameValue(item);
                            if (wasReverted) {
                                Log.Add(item.instanceObject.ToString());
                            }
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }

            if (ComponentOverrides) {
                Log.Add("- ComponentOverrides");
                foreach (var item in materializedComponentOverrides) {
                    if (IgnoreComponents.Contains(item.instanceObject.GetType().Name)) continue;
                    switch (mode) {
                        case ModifyMode.Apply:
                            Log.Add(item.instanceObject.ToString());
                            item.Apply(SelectedApplyTargetPath);
                            break;
                        case ModifyMode.Revert:
                            Log.Add(item.instanceObject.ToString());
                            item.Revert();
                            break;
                        case ModifyMode.RevertSameValue:
                            bool wasComponentReverted = RevertSameValue(item);
                            if (wasComponentReverted) {
                                Log.Add(item.instanceObject.ToString());
                            }
                            break;
                    }
                }
                UpdateModifiedList();
                Log.Add("");
            }

            if (mode == ModifyMode.Apply) {
                Debug.Log("Apply Finished");
                Log.Add("Apply Finished");
            } else {
                Debug.Log("Revert Finished");
                Log.Add("Revert Finished");
            }
        }

        public void ApplyItem(PrefabOverride item) {
            item.Apply(SelectedApplyTargetPath);
            UpdateModifiedList();
        }

        public void RevertItem(PrefabOverride item) {
            item.Revert();
            UpdateModifiedList();
        }

        public void ApplyProperty(SerializedProperty prop) {
            PrefabUtility.ApplyPropertyOverride(prop, SelectedApplyTargetPath, InteractionMode.UserAction);
            UpdateModifiedList();
        }

        public void RevertProperty(SerializedProperty prop) {
            PrefabUtility.RevertPropertyOverride(prop, InteractionMode.UserAction);
            UpdateModifiedList();
        }

        public void ApplySection(IReadOnlyList<PrefabOverride> list) {
            if (list == null) return;
            foreach (var item in list) {
                item.Apply(SelectedApplyTargetPath);
            }
            UpdateModifiedList();
        }

        public void RevertSection(IReadOnlyList<PrefabOverride> list) {
            if (list == null) return;
            foreach (var item in list) {
                item.Revert();
            }
            UpdateModifiedList();
        }
        #endregion

        #region 同値判定・Revert
        public List<SerializedProperty> GetSameValues(ObjectOverride componentOverride) {
            return PrefabWindowUtility.GetSameValueProperties(componentOverride, PropertyModifications);
        }

        public bool RevertSameValue(ObjectOverride componentOverride) {
            var sameValues = GetSameValues(componentOverride);
            if (sameValues == null || sameValues.Count == 0) {
                return false;
            }
            foreach (var item in sameValues) {
                PrefabUtility.RevertPropertyOverride(item, InteractionMode.UserAction);
            }
            UpdateModifiedList();
            return true;
        }

        public bool CheckAllPropertiesSame(SerializedObject instanceSO, SerializedObject originalSO, List<PropertyModification> mods) {
            if (mods == null || mods.Count == 0) return true;

            foreach (var mod in mods) {
                var instanceProp = GetCachedProperty(instanceSO, mod.propertyPath);
                var originalProp = GetCachedProperty(originalSO, mod.propertyPath);
                if (instanceProp == null || originalProp == null) continue;
                if (!SerializedProperty.DataEquals(instanceProp, originalProp)) {
                    return false;
                }
            }
            return true;
        }
        #endregion

        #region プロパティグループ化
        public GroupedPropertyData GetOrCreateGroupedPropertyData(ObjectOverride item, Object original, List<PropertyModification> modList, out bool cacheHit) {
            if (groupedPropertyCache.TryGetValue(original, out var cached)) {
                cacheHit = true;
                return cached;
            }
            cacheHit = false;

            // 親プロパティでグループ化
            var groupedPaths = GroupPropertyPaths(modList);
            // 最上位の親でさらにグループ化
            var topLevelGroups = GroupByTopLevelParent(groupedPaths);

            // relatedModsも事前計算してキャッシュ
            var relatedModsCache = new Dictionary<string, List<PropertyModification>>();
            foreach (var kvp in topLevelGroups) {
                foreach (var path in kvp.Value) {
                    if (!relatedModsCache.ContainsKey(path)) {
                        relatedModsCache[path] = GetRelatedMods(path, modList);
                    }
                }
            }

            // 同値判定結果を事前計算してキャッシュ
            var sameValueCache = new Dictionary<string, bool>();
            var instanceSO = GetCachedSerializedObject(item.instanceObject);
            var originalSO = GetCachedSerializedObject(original);
            foreach (var kvp in relatedModsCache) {
                sameValueCache[kvp.Key] = CheckAllPropertiesSame(instanceSO, originalSO, kvp.Value);
            }

            cached = new GroupedPropertyData {
                topLevelGroups = topLevelGroups,
                relatedModsCache = relatedModsCache,
                sameValueCache = sameValueCache
            };
            groupedPropertyCache[original] = cached;
            return cached;
        }

        HashSet<string> GroupPropertyPaths(List<PropertyModification> modList) {
            var result = new HashSet<string>();

            foreach (var mod in modList) {
                var path = mod.propertyPath;
                var vectorParent = GetParentPropertyPath(path, ChildSuffixes);
                if (vectorParent != null) {
                    if (!result.Contains(vectorParent)) {
                        result.Add(vectorParent);
                    }
                } else if (!IsChildOfExisting(path, result, ChildSuffixes)) {
                    result.Add(path);
                }
            }
            return result;
        }

        Dictionary<string, List<string>> GroupByTopLevelParent(HashSet<string> paths) {
            var result = new Dictionary<string, List<string>>();

            foreach (var path in paths) {
                var dotIndex = path.IndexOf('.');
                string topParent;
                string childPath;

                if (dotIndex > 0) {
                    topParent = path.Substring(0, dotIndex);
                    childPath = path;
                } else {
                    topParent = path;
                    childPath = path;
                }

                if (!result.TryGetValue(topParent, out var list)) {
                    list = new List<string>();
                    result.Add(topParent, list);
                }
                list.Add(childPath);
            }
            return result;
        }

        public List<PropertyModification> GetRelatedMods(string path, List<PropertyModification> modList) {
            var result = new List<PropertyModification>();
            foreach (var mod in modList) {
                if (mod.propertyPath == path) {
                    result.Add(mod);
                } else if (mod.propertyPath.StartsWith(path)) {
                    var remaining = mod.propertyPath.Substring(path.Length);
                    foreach (var suffix in ChildSuffixes) {
                        if (suffix == ".Array.data[") {
                            if (remaining.StartsWith(suffix)) {
                                result.Add(mod);
                                break;
                            }
                        } else if (remaining == suffix) {
                            result.Add(mod);
                            break;
                        }
                    }
                }
            }
            return result;
        }

        string GetParentPropertyPath(string path, string[] childSuffixes) {
            foreach (var suffix in childSuffixes) {
                if (suffix == ".Array.data[") {
                    var idx = path.LastIndexOf(suffix);
                    if (idx > 0) {
                        return path.Substring(0, idx);
                    }
                } else if (path.EndsWith(suffix)) {
                    return path.Substring(0, path.Length - suffix.Length);
                }
            }
            return null;
        }

        bool IsChildOfExisting(string path, HashSet<string> existingPaths, string[] childSuffixes) {
            foreach (var existing in existingPaths) {
                foreach (var suffix in childSuffixes) {
                    if (suffix == ".Array.data[") {
                        if (path.StartsWith(existing + suffix)) {
                            return true;
                        }
                    } else if (path == existing + suffix) {
                        return true;
                    }
                }
            }
            return false;
        }

        public string GetPropertyDisplayName(string propertyPath, Object instanceObject) {
            var match = PrefabWindowUtility.BlendShapeRegex.Match(propertyPath);
            if (match.Success && instanceObject is SkinnedMeshRenderer smr) {
                var idx = int.Parse(match.Groups[1].Value);
                if (smr.sharedMesh != null && idx < smr.sharedMesh.blendShapeCount) {
                    return $"BlendShape[{idx}]: {smr.sharedMesh.GetBlendShapeName(idx)}";
                }
            }
            var lastDot = propertyPath.LastIndexOf('.');
            return lastDot >= 0 ? propertyPath.Substring(lastDot + 1) : propertyPath;
        }
        #endregion
    }
}
#endif
