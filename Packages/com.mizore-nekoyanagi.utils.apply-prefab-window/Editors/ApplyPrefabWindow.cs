#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;
using static MizoreNekoyanagi.PublishUtil.ApplyPrefab.Localization.LocalizationManager;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    /// <summary>
    /// Prefab変更をApply/RevertするためのEditorWindow（UI専用）
    /// </summary>
    public class ApplyPrefabWindow : EditorWindow {
        // ロジック処理を担当するクラス
        ApplyPrefabWindowLogic logic = new ApplyPrefabWindowLogic();

        // プロファイリング
        bool enableProfiling = false;
        readonly System.Diagnostics.Stopwatch profilingStopwatch = new System.Diagnostics.Stopwatch();
        double lastHeaderTime;
        double lastLeftPanelTime;
        double lastTotalTime;
        int onGuiCallCount = 0;
        int getThumbnailCallCount = 0;
        double lastDrawChangesListTime;
        double lastGetCacheTime;
        int totalItemCount = 0;
        double lastObjOverridesTime;
        double lastCompOverridesTime;
        double lastDrawOverrideItemTime;
        int drawOverrideItemCount = 0;
        double lastDrawInlinePropertyListTime;
        int drawInlinePropertyListCount = 0;
        double lastPropertyFieldTime;
        int propertyFieldCount = 0;
        double lastGroupedDataTime;
        int groupedDataCacheHit = 0;
        int groupedDataCacheMiss = 0;
        bool autoLogEnabled = false;
        float autoLogStartTime;
        int autoLogStartCallCount;

        // UIカラー定数
        static readonly Color APPLY_BUTTON_COLOR = new Color(0.6f, 0.8f, 1);
        static readonly Color SELECTED_ITEM_BG_COLOR = new Color(0.3f, 0.5f, 0.8f, 0.3f);

        // UIサイズ定数
        const float BUTTON_WIDTH_SMALL = 50f;
        const float BUTTON_WIDTH_MEDIUM = 100f;
        const float BUTTON_WIDTH_LARGE = 120f;
        const float ICON_SIZE = 16f;
        const float LIST_ITEM_HEIGHT = 20f;
        const float SMALL_BUTTON_WIDTH = 20f;
        const float RS_BUTTON_WIDTH = 24f;
        const float LEFT_PANEL_WIDTH = 180f;

        // ボタンラベル
        static GUIContent RevertSameValueContent => new GUIContent("RS", L("ApplyPrefabWindow.Tooltips.RevertSameValue"));

        // スクロール位置
        Vector2 scroll;
        Vector2 scroll_log;
        Vector2 scroll_left;

        // 左パネルナビゲーション用：各セクションのY位置
        enum SectionType { AddedGameObjects, AddedComponents, RemovedGameObjects, RemovedComponents, ObjectOverrides, ComponentOverrides }
        Dictionary<SectionType, float> sectionYPositions = new Dictionary<SectionType, float>();
        SectionType? pendingScrollTarget = null;

        // インライン展開用
        HashSet<Object> expandedOverrides = new HashSet<Object>();
        HashSet<Object> selectedOverrides = new HashSet<Object>();
        Object lastSelectedOverride;
        List<Object> displayedOverrideOrder = new List<Object>();

        // セクション折り畳み状態
        bool foldoutAddedGameObjects = true;
        bool foldoutAddedComponents = true;
        bool foldoutRemovedComponents = true;
        bool foldoutObjectOverrides = true;
        bool foldoutComponentOverrides = true;
#if UNITY_2022_1_OR_NEWER
        bool foldoutRemovedGameObjects = true;
#endif
        // Foldout状態同期用キャッシュ
        Dictionary<(int, string), bool> foldoutStateCache = new Dictionary<(int, string), bool>();

        [MenuItem("Mizore/Prefab Utils/Apply Prefab Window")]
        public static void ShowWindow() {
            var window = (ApplyPrefabWindow)EditorWindow.GetWindow(typeof(ApplyPrefabWindow));
            window.titleContent = new GUIContent("Apply Prefab Window");
            window.Show();
        }

        void OnEnable() {
        }

        void OnDisable() {
        }

        void Update() {
            if (EditorApplication.isPlaying) return;
            if (logic.UpdateSelection(Selection.activeGameObject)) {
                expandedOverrides.Clear();
                selectedOverrides.Clear();
                lastSelectedOverride = null;
                Repaint();
            }
        }

        void OnHierarchyChange() {
            logic.UpdateModifiedList();
            Repaint();
        }

        void OnFocus() {
            logic.UpdateModifiedList();
        }

        void OnGUI() {
            if (EditorApplication.isPlaying) {
                EditorGUILayout.HelpBox(L("ApplyPrefabWindow.HelpBox.PlayModeWarning"), MessageType.Warning);
                return;
            }

            // 初期状態のチェック
            if (logic.SelectedObj == null || EditorUtility.IsPersistent(logic.SelectedObj)) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Refresh"), GUILayout.Width(BUTTON_WIDTH_MEDIUM))) {
                    logic.UpdateModifiedList();
                }
                EditorGUILayout.HelpBox(L("ApplyPrefabWindow.HelpBox.SelectGameObject"), MessageType.Warning);
                return;
            }
            if (logic.RootObj == null) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Refresh"), GUILayout.Width(BUTTON_WIDTH_MEDIUM))) {
                    logic.UpdateModifiedList();
                }
                EditorGUILayout.HelpBox(L("ApplyPrefabWindow.HelpBox.SelectPrefabObject"), MessageType.Warning);
                return;
            }

            const float PROFILING_BAR_HEIGHT = 20f;

            if (enableProfiling) {
                onGuiCallCount++;
                getThumbnailCallCount = 0;
                lastDrawOverrideItemTime = 0;
                drawOverrideItemCount = 0;
                lastDrawInlinePropertyListTime = 0;
                drawInlinePropertyListCount = 0;
                lastPropertyFieldTime = 0;
                propertyFieldCount = 0;
                lastGroupedDataTime = 0;
                groupedDataCacheHit = 0;
                groupedDataCacheMiss = 0;
                profilingStopwatch.Restart();
            }

            DrawHeader();
            PrefabWindowUtility.DrawSeparator(2);

            if (enableProfiling) {
                lastHeaderTime = profilingStopwatch.Elapsed.TotalMilliseconds;
                profilingStopwatch.Restart();
            }

            float panelHeight = position.height - 90 - PROFILING_BAR_HEIGHT;
            if (panelHeight < 100) panelHeight = 100;

            DrawMainPanel(panelHeight);

            if (enableProfiling) {
                lastLeftPanelTime = profilingStopwatch.Elapsed.TotalMilliseconds;
                lastTotalTime = lastHeaderTime + lastLeftPanelTime;
                CheckAutoLog();
            }

            GUILayout.FlexibleSpace();
            DrawProfilingInfo();
        }

        #region ヘッダー描画
        void DrawHeader() {
            using (new EditorGUILayout.HorizontalScope()) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Refresh"), GUILayout.Width(BUTTON_WIDTH_MEDIUM))) {
                    logic.UpdateModifiedList();
                }
                GUILayout.FlexibleSpace();
            }
            DrawPrefabInfoCompact();
        }

        void DrawPrefabInfoCompact() {
            using (new EditorGUILayout.HorizontalScope()) {
                var rootIcon = logic.GetCachedIcon(logic.RootObj);
                EditorGUILayout.LabelField(new GUIContent(L("ApplyPrefabWindow.Labels.Root"), rootIcon), GUILayout.Width(50));
                if (GUILayout.Button(logic.RootObj.name, EditorStyles.miniButton, GUILayout.MaxWidth(150))) {
                    EditorGUIUtility.PingObject(logic.RootObj);
                    Selection.activeObject = logic.RootObj;
                }

                var prefabIcon = EditorGUIUtility.IconContent("Prefab Icon").image;
                EditorGUILayout.LabelField(new GUIContent(L("ApplyPrefabWindow.Labels.Prefab"), prefabIcon), GUILayout.Width(60));
                if (GUILayout.Button(System.IO.Path.GetFileName(logic.PrefabFilePath), EditorStyles.miniButton, GUILayout.MaxWidth(150))) {
                    EditorGUIUtility.PingObject(logic.PrefabFileAsset);
                }

                EditorGUILayout.LabelField($"({logic.PrefabTypeStr})", GUILayout.Width(80));
            }

            // Prefab Variant階層表示
            if (logic.PrefabHierarchy.Count > 1) {
                using (new EditorGUILayout.HorizontalScope()) {
                    EditorGUILayout.LabelField(L("ApplyPrefabWindow.Labels.Hierarchy"), GUILayout.Width(70));
                    for (int i = 0; i < logic.PrefabHierarchy.Count; i++) {
                        var layer = logic.PrefabHierarchy[i];
                        var typeLabel = PrefabWindowUtility.GetPrefabTypeShortName(layer.type);
                        var isLast = (i == logic.PrefabHierarchy.Count - 1);
                        var style = isLast ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel;
                        EditorGUILayout.LabelField($"[{typeLabel}] {layer.prefabAsset.name}", style, GUILayout.Width(120));
                        if (!isLast) {
                            EditorGUILayout.LabelField(L("ApplyPrefabWindow.Symbols.Arrow"), GUILayout.Width(20));
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }
        #endregion

        #region メインパネル描画
        void DrawMainPanel(float height) {
            using (new EditorGUILayout.VerticalScope(GUILayout.Height(height))) {
                // 上部：設定とアクション
                using (new EditorGUILayout.HorizontalScope()) {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(200))) {
                        DrawConfirmOptions();
                    }
                    GUILayout.FlexibleSpace();
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(180))) {
                        DrawActionButtonsInline();
                    }
                }

                PrefabWindowUtility.DrawSeparator();

                // 左右分割パネル
                using (new EditorGUILayout.HorizontalScope()) {
                    // 左パネル：カテゴリナビゲーション
                    DrawLeftNavigationPanel();

                    // 右パネル：変更一覧
                    using (new EditorGUILayout.VerticalScope()) {
                        // 展開操作バー
                        using (new EditorGUILayout.HorizontalScope()) {
                            if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.ExpandAll"), EditorStyles.miniButtonLeft, GUILayout.Width(80))) {
                                ExpandAllOverrides();
                            }
                            if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.CollapseAll"), EditorStyles.miniButtonRight, GUILayout.Width(80))) {
                                CollapseAllOverrides();
                            }
                            GUILayout.FlexibleSpace();
                            if (selectedOverrides.Count > 0) {
                                EditorGUILayout.LabelField($"{L("ApplyPrefabWindow.Labels.Selected")} {selectedOverrides.Count}", EditorStyles.miniLabel, GUILayout.Width(80));
                            }
                        }

                        // 変更一覧
                        scroll = EditorGUILayout.BeginScrollView(scroll);
                        HandleKeyboardNavigation();
                        HandlePendingScrollTarget();
                        DrawChangesList();
                        EditorGUILayout.EndScrollView();
                    }
                }

                DrawLogSectionCompact();
            }
        }

        void DrawConfirmOptions() {
            logic.ConfirmWhenApply = EditorGUILayout.Toggle(L("ApplyPrefabWindow.Toggles.ConfirmWhenApply"), logic.ConfirmWhenApply);
            logic.ConfirmWhenRevert = EditorGUILayout.Toggle(L("ApplyPrefabWindow.Toggles.ConfirmWhenRevert"), logic.ConfirmWhenRevert);
        }

        void DrawActionButtonsInline() {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using (new EditorGUI.DisabledGroupScope(!logic.IsOverwritable)) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.ApplyAll"), GUILayout.Height(24))) {
                    if (EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.ApplyAllChanges"), L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.Log.Clear();
                        logic.ModifyPrefab(ApplyPrefabWindowLogic.ModifyMode.Apply);
                    }
                }
            }
            GUI.backgroundColor = tempColor;

            using (new EditorGUILayout.HorizontalScope()) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.RevertAll"))) {
                    if (EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.RevertAllChanges"), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.Log.Clear();
                        logic.ModifyPrefab(ApplyPrefabWindowLogic.ModifyMode.Revert);
                    }
                }
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.RevertSame"))) {
                    if (EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Buttons.RevertSame"), L("ApplyPrefabWindow.Dialogs.RevertSameValue"), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.Log.Clear();
                        logic.ModifyPrefab(ApplyPrefabWindowLogic.ModifyMode.RevertSameValue);
                    }
                }
            }
        }

        void DrawLeftNavigationPanel() {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(LEFT_PANEL_WIDTH))) {
                // 上部：ナビゲーション（固定、スクロールなし）
                EditorGUILayout.LabelField(L("ApplyPrefabWindow.Labels.FilterNavigation"), EditorStyles.boldLabel);

                // フィルター状態に関係なくリストを取得
                var addedGOList = logic.GetCachedAddedGameObjects();
                var addedCompList = logic.GetCachedAddedComponents();
                var removedCompList = logic.GetCachedRemovedComponents();
                var objOverrideList = logic.GetCachedObjectOverrides();
                var compOverrideList = logic.GetCachedComponentOverrides();
#if UNITY_2022_1_OR_NEWER
                var removedGOList = logic.GetCachedRemovedGameObjects();
#endif

                // Added GameObjects
                DrawNavigationItemWithFilter(
                    SectionType.AddedGameObjects,
                    L("ApplyPrefabWindow.Navigation.AddedGO"),
                    addedGOList?.Count ?? 0,
                    ref logic.AddGameObjects,
                    ref foldoutAddedGameObjects);

                // Added Components
                DrawNavigationItemWithFilter(
                    SectionType.AddedComponents,
                    L("ApplyPrefabWindow.Navigation.AddedComp"),
                    addedCompList?.Count ?? 0,
                    ref logic.AddComponents,
                    ref foldoutAddedComponents);

#if UNITY_2022_1_OR_NEWER
                // Removed GameObjects
                DrawNavigationItemWithFilter(
                    SectionType.RemovedGameObjects,
                    L("ApplyPrefabWindow.Navigation.RemovedGO"),
                    removedGOList?.Count ?? 0,
                    ref logic.RemoveGameObjects,
                    ref foldoutRemovedGameObjects);
#endif

                // Removed Components
                DrawNavigationItemWithFilter(
                    SectionType.RemovedComponents,
                    L("ApplyPrefabWindow.Navigation.RemovedComp"),
                    removedCompList?.Count ?? 0,
                    ref logic.RemoveComponents,
                    ref foldoutRemovedComponents);

                // Object Overrides
                DrawNavigationItemWithFilter(
                    SectionType.ObjectOverrides,
                    L("ApplyPrefabWindow.Navigation.ObjOverride"),
                    objOverrideList?.Count ?? 0,
                    ref logic.ObjectOverrides,
                    ref foldoutObjectOverrides);

                // Component Overrides
                DrawNavigationItemWithFilter(
                    SectionType.ComponentOverrides,
                    L("ApplyPrefabWindow.Navigation.CompOverride"),
                    compOverrideList?.Count ?? 0,
                    ref logic.ComponentOverrides,
                    ref foldoutComponentOverrides);

                // 下部：Component Filter（コンポーネントがある場合のみ表示）
                if (logic.FirstComponents.Any()) {
                    PrefabWindowUtility.DrawSeparator();
                    DrawComponentFilterCompact();
                }
            }
        }

        void DrawComponentFilterCompact() {
            using (new EditorGUILayout.HorizontalScope()) {
                EditorGUILayout.LabelField(L("ApplyPrefabWindow.Labels.Components"), EditorStyles.boldLabel);
                if (logic.IgnoreComponents.Count != 0) {
                    if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Reset"), EditorStyles.miniButton, GUILayout.Width(45))) {
                        logic.IgnoreComponents.Clear();
                        logic.ClearFilteredListCache();
                    }
                }
            }
            scroll_left = EditorGUILayout.BeginScrollView(scroll_left);
            foreach (var item in logic.FirstComponents) {
                var componentName = item.GetType().Name;
                using (new EditorGUILayout.HorizontalScope()) {
                    var icon = logic.GetCachedIcon(item);
                    if (icon != null) {
                        GUILayout.Label(new GUIContent(icon), GUILayout.Width(ICON_SIZE), GUILayout.Height(ICON_SIZE));
                    }
                    EditorGUI.BeginChangeCheck();
                    var isComponentEnabled = GUILayout.Toggle(!logic.IgnoreComponents.Contains(componentName), componentName, EditorStyles.miniButton);
                    if (EditorGUI.EndChangeCheck()) {
                        if (isComponentEnabled) {
                            logic.IgnoreComponents.Remove(componentName);
                        } else {
                            logic.IgnoreComponents.Add(componentName);
                        }
                        logic.ClearFilteredListCache();
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawNavigationItemWithFilter(SectionType section, string label, int count, ref bool filterEnabled, ref bool foldout) {
            // 差分がない場合は何も表示しない
            if (count == 0) return;

            using (new EditorGUILayout.HorizontalScope()) {
                // ナビゲーションボタン（有効な場合のみアクティブ）
                using (new EditorGUI.DisabledGroupScope(!filterEnabled)) {
                    if (GUILayout.Button($"{label} ({count})", EditorStyles.miniButton)) {
                        pendingScrollTarget = section;
                        foldout = true;
                        Repaint();
                    }
                }

                // フィルターチェックボックス（常に操作可能）
                EditorGUI.BeginChangeCheck();
                filterEnabled = GUILayout.Toggle(filterEnabled, GUIContent.none, GUILayout.Width(16));
                if (EditorGUI.EndChangeCheck()) {
                    logic.UpdateModifiedList();
                }
            }
        }

        void HandlePendingScrollTarget() {
            if (pendingScrollTarget == null) return;

            var target = pendingScrollTarget.Value;
            if (sectionYPositions.TryGetValue(target, out float yPos)) {
                scroll.y = yPos;
                pendingScrollTarget = null;
            }
        }
        #endregion

        #region 変更リスト描画
        void DrawChangesList() {
            var changesListStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;

            displayedOverrideOrder.Clear();

            var addedGOList = logic.AddGameObjects ? logic.GetCachedAddedGameObjects() : null;
            var addedCompList = logic.AddComponents ? logic.GetCachedAddedComponents() : null;
            var removedCompList = logic.RemoveComponents ? logic.GetCachedRemovedComponents() : null;
            var objOverrideList = logic.ObjectOverrides ? logic.GetCachedObjectOverrides() : null;
            var compOverrideList = logic.ComponentOverrides ? logic.GetCachedComponentOverrides() : null;
#if UNITY_2022_1_OR_NEWER
            var removedGOList = logic.RemoveGameObjects ? logic.GetCachedRemovedGameObjects() : null;
#endif

            if (changesListStopwatch != null) {
                lastGetCacheTime = changesListStopwatch.Elapsed.TotalMilliseconds;
            }

            int totalCount = 0;
            if (addedGOList != null) totalCount += addedGOList.Count;
            if (addedCompList != null) totalCount += addedCompList.Count;
#if UNITY_2022_1_OR_NEWER
            if (removedGOList != null) totalCount += removedGOList.Count;
#endif
            if (removedCompList != null) totalCount += removedCompList.Count;
            if (objOverrideList != null) totalCount += objOverrideList.Count;
            if (compOverrideList != null) totalCount += compOverrideList.Count;
            totalItemCount = totalCount;

            EditorGUILayout.LabelField($"{L("ApplyPrefabWindow.Labels.Changes")} ({totalCount})", EditorStyles.boldLabel);

            // Added GameObjects
            if (addedGOList != null && addedGOList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutAddedGameObjects = EditorGUILayout.Foldout(foldoutAddedGameObjects, $"{L("ApplyPrefabWindow.Sections.AddedGameObjects")} ({addedGOList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons(L("ApplyPrefabWindow.Sections.AddedGameObjects"), addedGOList, null);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.AddedGameObjects] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutAddedGameObjects) {
                    EditorGUI.indentLevel++;
                    foreach (var item in addedGOList) {
                        DrawChangeListItem(item.instanceGameObject, item.instanceGameObject, item);
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Added Components
            if (addedCompList != null && addedCompList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutAddedComponents = EditorGUILayout.Foldout(foldoutAddedComponents, $"{L("ApplyPrefabWindow.Sections.AddedComponents")} ({addedCompList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons(L("ApplyPrefabWindow.Sections.AddedComponents"), addedCompList, null);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.AddedComponents] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutAddedComponents) {
                    EditorGUI.indentLevel++;
                    foreach (var item in addedCompList) {
                        DrawChangeListItem(item.instanceComponent, item.instanceComponent, item);
                    }
                    EditorGUI.indentLevel--;
                }
            }

#if UNITY_2022_1_OR_NEWER
            // Removed GameObjects
            if (removedGOList != null && removedGOList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutRemovedGameObjects = EditorGUILayout.Foldout(foldoutRemovedGameObjects, $"{L("ApplyPrefabWindow.Sections.RemovedGameObjects")} ({removedGOList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons(L("ApplyPrefabWindow.Sections.RemovedGameObjects"), removedGOList, null);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.RemovedGameObjects] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutRemovedGameObjects) {
                    EditorGUI.indentLevel++;
                    foreach (var item in removedGOList) {
                        DrawChangeListItem(item.assetGameObject, item.assetGameObject, item);
                    }
                    EditorGUI.indentLevel--;
                }
            }
#endif

            // Removed Components
            if (removedCompList != null && removedCompList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutRemovedComponents = EditorGUILayout.Foldout(foldoutRemovedComponents, $"{L("ApplyPrefabWindow.Sections.RemovedComponents")} ({removedCompList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons(L("ApplyPrefabWindow.Sections.RemovedComponents"), removedCompList, null);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.RemovedComponents] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutRemovedComponents) {
                    EditorGUI.indentLevel++;
                    foreach (var item in removedCompList) {
                        DrawChangeListItem(item.assetComponent, item.assetComponent, item);
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Object Overrides
            var objOverridesStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;
            if (objOverrideList != null && objOverrideList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutObjectOverrides = EditorGUILayout.Foldout(foldoutObjectOverrides, $"{L("ApplyPrefabWindow.Sections.ObjectOverrides")} ({objOverrideList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons<PrefabOverride>(L("ApplyPrefabWindow.Sections.ObjectOverrides"), null, objOverrideList);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.ObjectOverrides] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutObjectOverrides) {
                    EditorGUI.indentLevel++;
                    foreach (var item in objOverrideList) {
                        DrawOverrideItemWithInlineExpand(item);
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if (objOverridesStopwatch != null) {
                lastObjOverridesTime = objOverridesStopwatch.Elapsed.TotalMilliseconds;
            }

            // Component Overrides
            var compOverridesStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;
            if (compOverrideList != null && compOverrideList.Count > 0) {
                using (new EditorGUILayout.HorizontalScope()) {
                    foldoutComponentOverrides = EditorGUILayout.Foldout(foldoutComponentOverrides, $"{L("ApplyPrefabWindow.Sections.ComponentOverrides")} ({compOverrideList.Count})", true);
                    GUILayout.FlexibleSpace();
                    DrawSectionApplyRevertButtons<PrefabOverride>(L("ApplyPrefabWindow.Sections.ComponentOverrides"), null, compOverrideList);
                }
                if (Event.current.type == EventType.Repaint) {
                    sectionYPositions[SectionType.ComponentOverrides] = GUILayoutUtility.GetLastRect().y;
                }
                if (foldoutComponentOverrides) {
                    EditorGUI.indentLevel++;
                    foreach (var item in compOverrideList) {
                        DrawOverrideItemWithInlineExpand(item);
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if (compOverridesStopwatch != null) {
                lastCompOverridesTime = compOverridesStopwatch.Elapsed.TotalMilliseconds;
            }

            if (changesListStopwatch != null) {
                lastDrawChangesListTime = changesListStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        void DrawSectionApplyRevertButtons<T>(string sectionName, List<T> prefabOverrideList, List<ObjectOverride> objectOverrideList) where T : PrefabOverride {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using (new EditorGUI.DisabledGroupScope(!logic.IsOverwritable)) {
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Apply"), EditorStyles.miniButtonLeft, GUILayout.Width(SMALL_BUTTON_WIDTH))) {
                    if (!logic.ConfirmWhenApply || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.ApplySection", sectionName), L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.ApplySection(prefabOverrideList, objectOverrideList);
                    }
                }
            }
            GUI.backgroundColor = tempColor;

            if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Revert"), EditorStyles.miniButtonRight, GUILayout.Width(SMALL_BUTTON_WIDTH))) {
                if (!logic.ConfirmWhenRevert || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.RevertSection", sectionName), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                    logic.RevertSection(prefabOverrideList, objectOverrideList);
                }
            }
        }

        void DrawChangeListItem(Object displayObj, Object targetObj, PrefabOverride overrideItem) {
            DrawListItemBase(displayObj, false, () => {
                EditorGUIUtility.PingObject(displayObj);
            }, () => {
                if (!logic.ConfirmWhenApply || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.ApplyItem", targetObj), L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.No"))) {
                    logic.ApplyItem(overrideItem);
                }
            }, () => {
                if (!logic.ConfirmWhenRevert || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.RevertItem", targetObj), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                    logic.RevertItem(overrideItem);
                }
            });
        }

        void DrawListItemBase(Object obj, bool isSelected, System.Action onSelect, System.Action onApply, System.Action onRevert) {
            var rect = GUILayoutUtility.GetRect(0, LIST_ITEM_HEIGHT + 4, GUILayout.ExpandWidth(true));
            var indentOffset = EditorGUI.indentLevel * 15f;
            rect.x += indentOffset;
            rect.width -= indentOffset;

            if (isSelected) {
                EditorGUI.DrawRect(rect, SELECTED_ITEM_BG_COLOR);
            }
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);

            var innerRect = new Rect(rect.x + 4, rect.y + 2, rect.width - 8, LIST_ITEM_HEIGHT);
            var iconRect = new Rect(innerRect.x, innerRect.y, ICON_SIZE, ICON_SIZE);
            var icon = logic.GetCachedIcon(obj);
            if (icon != null) {
                GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit);
            }

            var buttonR = new Rect(innerRect.xMax - SMALL_BUTTON_WIDTH, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT);
            var buttonA = new Rect(buttonR.x - SMALL_BUTTON_WIDTH - 2, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT);
            var labelRect = new Rect(iconRect.xMax + 4, innerRect.y, buttonA.x - iconRect.xMax - 8, LIST_ITEM_HEIGHT);

            if (onSelect != null) {
                if (GUI.Button(labelRect, obj.name, EditorStyles.label)) {
                    onSelect.Invoke();
                }
            } else {
                GUI.Label(labelRect, obj.name);
            }

            if (GUI.Button(buttonA, L("ApplyPrefabWindow.Buttons.Apply"))) {
                onApply?.Invoke();
            }
            if (GUI.Button(buttonR, L("ApplyPrefabWindow.Buttons.Revert"))) {
                onRevert?.Invoke();
            }
        }
        #endregion

        #region Override詳細描画
        void DrawOverrideItemWithInlineExpand(ObjectOverride item) {
            var itemStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;
            if (enableProfiling) drawOverrideItemCount++;
            var obj = item.instanceObject;

            displayedOverrideOrder.Add(obj);

            bool isExpanded = expandedOverrides.Contains(obj);
            bool isSelected = selectedOverrides.Contains(obj);

            var original = item.GetAssetObject();
            int propCount = 0;
            if (logic.PropertyModifications.TryGetValue(original, out var modList)) {
                propCount = modList.Count;
            }

            var rect = GUILayoutUtility.GetRect(0, LIST_ITEM_HEIGHT + 4, GUILayout.ExpandWidth(true));
            var indentOffset = EditorGUI.indentLevel * 15f;
            rect.x += indentOffset;
            rect.width -= indentOffset;

            if (isSelected) {
                EditorGUI.DrawRect(rect, SELECTED_ITEM_BG_COLOR);
            } else if (isExpanded) {
                EditorGUI.DrawRect(rect, new Color(0.25f, 0.25f, 0.25f, 0.3f));
            }
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);

            var innerRect = new Rect(rect.x + 4, rect.y + 2, rect.width - 8, LIST_ITEM_HEIGHT);
            var foldoutRect = new Rect(innerRect.x, innerRect.y, 16, LIST_ITEM_HEIGHT);

            if (propCount > 0) {
                var arrow = isExpanded ? L("ApplyPrefabWindow.Symbols.Expanded") : L("ApplyPrefabWindow.Symbols.Collapsed");
                if (GUI.Button(foldoutRect, arrow, EditorStyles.label)) {
                    if (isExpanded) {
                        expandedOverrides.Remove(obj);
                    } else {
                        expandedOverrides.Add(obj);
                    }
                }
            }

            var iconRect = new Rect(foldoutRect.xMax + 2, innerRect.y, ICON_SIZE, ICON_SIZE);
            var icon = logic.GetCachedIcon(obj);
            if (icon != null) {
                GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit);
            }

            // ボタン配置（右から: R, RS, A）
            var buttonR = new Rect(innerRect.xMax - SMALL_BUTTON_WIDTH, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT);
            var buttonRS = new Rect(buttonR.x - RS_BUTTON_WIDTH - 2, innerRect.y, RS_BUTTON_WIDTH, LIST_ITEM_HEIGHT);
            var buttonA = new Rect(buttonRS.x - SMALL_BUTTON_WIDTH - 2, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT);
            var labelRect = new Rect(iconRect.xMax + 4, innerRect.y, buttonA.x - iconRect.xMax - 8, LIST_ITEM_HEIGHT);
            var labelText = propCount > 0 ? $"{obj.name} ({propCount})" : obj.name;

            var e = Event.current;
            if (e.type == EventType.MouseDown && labelRect.Contains(e.mousePosition)) {
                if (e.clickCount == 2 && propCount > 0) {
                    if (isExpanded) {
                        expandedOverrides.Remove(obj);
                    } else {
                        expandedOverrides.Add(obj);
                    }
                } else {
                    HandleOverrideSelection(obj, e);
                    EditorGUIUtility.PingObject(obj);
                }
                e.Use();
                Repaint();
            }
            GUI.Label(labelRect, labelText);

            if (GUI.Button(buttonA, L("ApplyPrefabWindow.Buttons.Apply"))) {
                if (!logic.ConfirmWhenApply || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.ApplyItem", obj), L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.No"))) {
                    logic.ApplyItem(item);
                }
            }
            if (GUI.Button(buttonRS, RevertSameValueContent)) {
                RevertSameValueWithConfirm(item);
            }
            if (GUI.Button(buttonR, L("ApplyPrefabWindow.Buttons.Revert"))) {
                if (!logic.ConfirmWhenRevert || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.RevertItem", obj), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                    logic.RevertItem(item);
                }
            }

            if (isExpanded && propCount > 0) {
                DrawInlinePropertyList(item, original, modList);
            }

            if (itemStopwatch != null) {
                lastDrawOverrideItemTime += itemStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        void DrawInlinePropertyList(ObjectOverride item, Object original, List<PropertyModification> modList) {
            var inlineListStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;
            if (enableProfiling) drawInlinePropertyListCount++;
            EditorGUI.indentLevel++;

            var groupedData = logic.GetOrCreateGroupedPropertyData(item, original, modList);
            if (enableProfiling) {
                groupedDataCacheHit++;
            }
            var topLevelGroups = groupedData.topLevelGroups;
            var relatedModsCache = groupedData.relatedModsCache;
            var sameValueCache = groupedData.sameValueCache;

            foreach (var kvp in topLevelGroups) {
                var parentName = kvp.Key;
                var childPaths = kvp.Value;

                if (childPaths.Count == 1 && childPaths[0] == parentName) {
                    var relatedMods = relatedModsCache[parentName];
                    var isSame = sameValueCache.TryGetValue(parentName, out var s) && s;
                    DrawInlinePropertyItem(item, original, parentName, parentName, relatedMods, isSame);
                    continue;
                }

                EditorGUILayout.LabelField($"{parentName} ({childPaths.Count})", EditorStyles.boldLabel);
                EditorGUI.indentLevel++;

                foreach (var path in childPaths) {
                    var displayName = logic.GetPropertyDisplayName(path, item.instanceObject);
                    var relatedMods = relatedModsCache[path];
                    var isSame = sameValueCache.TryGetValue(path, out var s) && s;
                    DrawInlinePropertyItem(item, original, path, displayName, relatedMods, isSame);
                }

                EditorGUI.indentLevel--;
            }
            EditorGUI.indentLevel--;

            if (inlineListStopwatch != null) {
                lastDrawInlinePropertyListTime += inlineListStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        void DrawInlinePropertyItem(ObjectOverride item, Object original, string propertyPath, string displayName, List<PropertyModification> relatedMods, bool isSameValue) {
            var instanceSO = logic.GetCachedSerializedObject(item.instanceObject);
            var originalSO = logic.GetCachedSerializedObject(original);
            var instanceProp = logic.GetCachedProperty(instanceSO, propertyPath);
            var originalProp = logic.GetCachedProperty(originalSO, propertyPath);

            if (instanceProp == null) return;

            var cacheKey = (item.instanceObject.GetInstanceID(), propertyPath);
            if (foldoutStateCache.TryGetValue(cacheKey, out var cachedState)) {
                instanceProp.isExpanded = cachedState;
                if (originalProp != null) originalProp.isExpanded = cachedState;
            }

            bool prevInstanceExpanded = instanceProp.isExpanded;
            bool prevOriginalExpanded = originalProp?.isExpanded ?? false;

            if (isSameValue) {
                EditorGUI.BeginDisabledGroup(true);
            }

            using (new EditorGUILayout.HorizontalScope()) {
                EditorGUILayout.LabelField(displayName, GUILayout.Width(150));

                var propFieldStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew() : null;
                if (originalProp != null) {
                    EditorGUI.BeginChangeCheck();
                    if (enableProfiling) propertyFieldCount++;
                    EditorGUILayout.PropertyField(originalProp, GUIContent.none, true);
                    if (EditorGUI.EndChangeCheck()) {
                        originalSO.Update();
                    }
                } else {
                    EditorGUILayout.LabelField("null");
                }

                EditorGUILayout.LabelField(L("ApplyPrefabWindow.Symbols.Arrow"), GUILayout.Width(20));

                EditorGUI.BeginChangeCheck();
                if (enableProfiling) propertyFieldCount++;
                EditorGUILayout.PropertyField(instanceProp, GUIContent.none, true);
                if (EditorGUI.EndChangeCheck()) {
                    instanceSO.Update();
                }
                if (propFieldStopwatch != null) {
                    lastPropertyFieldTime += propFieldStopwatch.Elapsed.TotalMilliseconds;
                }

                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Apply"), GUILayout.Width(SMALL_BUTTON_WIDTH))) {
                    if (!logic.ConfirmWhenApply || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.ApplyProperty", propertyPath), L("ApplyPrefabWindow.Dialogs.Apply"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.ApplyProperty(instanceProp);
                    }
                }
                if (GUILayout.Button(L("ApplyPrefabWindow.Buttons.Revert"), GUILayout.Width(SMALL_BUTTON_WIDTH))) {
                    if (!logic.ConfirmWhenRevert || EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.RevertProperty", propertyPath), L("ApplyPrefabWindow.Dialogs.Yes"), L("ApplyPrefabWindow.Dialogs.No"))) {
                        logic.RevertProperty(instanceProp);
                    }
                }
            }

            if (isSameValue) {
                EditorGUI.EndDisabledGroup();
            }

            bool newState = instanceProp.isExpanded;
            if (originalProp != null && originalProp.isExpanded != prevOriginalExpanded) {
                newState = originalProp.isExpanded;
            } else if (instanceProp.isExpanded != prevInstanceExpanded) {
                newState = instanceProp.isExpanded;
            }

            if (newState != prevInstanceExpanded || newState != prevOriginalExpanded) {
                instanceProp.isExpanded = newState;
                if (originalProp != null) originalProp.isExpanded = newState;
                foldoutStateCache[cacheKey] = newState;
            }
        }
        #endregion

        #region 選択・展開操作
        void ExpandAllOverrides() {
            var objList = logic.ObjectOverrides ? logic.GetCachedObjectOverrides() : null;
            var compList = logic.ComponentOverrides ? logic.GetCachedComponentOverrides() : null;
            if (objList != null) {
                foreach (var item in objList) {
                    expandedOverrides.Add(item.instanceObject);
                }
            }
            if (compList != null) {
                foreach (var item in compList) {
                    expandedOverrides.Add(item.instanceObject);
                }
            }
        }

        void CollapseAllOverrides() {
            expandedOverrides.Clear();
        }

        void HandleKeyboardNavigation() {
            var e = Event.current;
            if (e.type != EventType.KeyDown) return;
            if (selectedOverrides.Count == 0) return;

            if (e.keyCode == KeyCode.RightArrow) {
                foreach (var obj in selectedOverrides) {
                    expandedOverrides.Add(obj);
                }
                e.Use();
                Repaint();
            } else if (e.keyCode == KeyCode.LeftArrow) {
                foreach (var obj in selectedOverrides) {
                    expandedOverrides.Remove(obj);
                }
                e.Use();
                Repaint();
            }
        }

        void HandleOverrideSelection(Object obj, Event e) {
            if (e.control || e.command) {
                if (selectedOverrides.Contains(obj)) {
                    selectedOverrides.Remove(obj);
                } else {
                    selectedOverrides.Add(obj);
                }
            } else if (e.shift && lastSelectedOverride != null) {
                int startIdx = displayedOverrideOrder.IndexOf(lastSelectedOverride);
                int endIdx = displayedOverrideOrder.IndexOf(obj);
                if (startIdx >= 0 && endIdx >= 0) {
                    int minIdx = Mathf.Min(startIdx, endIdx);
                    int maxIdx = Mathf.Max(startIdx, endIdx);
                    for (int i = minIdx; i <= maxIdx; i++) {
                        selectedOverrides.Add(displayedOverrideOrder[i]);
                    }
                } else {
                    selectedOverrides.Add(obj);
                }
            } else {
                selectedOverrides.Clear();
                selectedOverrides.Add(obj);
            }
            lastSelectedOverride = obj;
        }
        #endregion

        #region Revert Same Value
        void RevertSameValueWithConfirm(ObjectOverride item) {
            var sameValues = logic.GetSameValues(item);
            if (sameValues == null || sameValues.Count == 0) {
                Debug.Log(L("ApplyPrefabWindow.Log.NoSameValueProperties"));
                return;
            }
            if (logic.ConfirmWhenRevert) {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine(L("ApplyPrefabWindow.Log.ConfirmRevertSameValue", sameValues.Count));
                sb.AppendLine();
                foreach (var v in sameValues) {
                    sb.AppendLine($"  - {v.propertyPath}");
                }
                if (!EditorUtility.DisplayDialog(L("ApplyPrefabWindow.Buttons.RevertSame"), sb.ToString(), L("ApplyPrefabWindow.Dialogs.Revert"), L("ApplyPrefabWindow.Dialogs.Cancel"))) {
                    return;
                }
            }
            logic.RevertSameValue(item);
        }
        #endregion

        #region ログ描画
        void DrawLogSectionCompact() {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.MaxHeight(80))) {
                using (new EditorGUILayout.HorizontalScope()) {
                    EditorGUILayout.LabelField($"{L("ApplyPrefabWindow.Labels.Log")} ({logic.Log.Count})", EditorStyles.boldLabel);
                    if (logic.Log.Count > 0 && GUILayout.Button(L("ApplyPrefabWindow.Buttons.Clear"), EditorStyles.miniButton, GUILayout.Width(50))) {
                        logic.Log.Clear();
                    }
                }
                scroll_log = EditorGUILayout.BeginScrollView(scroll_log, GUILayout.MaxHeight(60));
                foreach (var item in logic.Log) {
                    EditorGUILayout.LabelField(item, EditorStyles.miniLabel);
                }
                EditorGUILayout.EndScrollView();
            }
        }
        #endregion

        #region プロファイリング
        void DrawProfilingInfo() {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)) {
                EditorGUI.BeginChangeCheck();
                enableProfiling = GUILayout.Toggle(enableProfiling, L("ApplyPrefabWindow.Labels.Profile"), EditorStyles.toolbarButton, GUILayout.Width(55));
                if (EditorGUI.EndChangeCheck()) {
                    if (enableProfiling) {
                        onGuiCallCount = 0;
                        Debug.Log(L("ApplyPrefabWindow.Log.ProfilingEnabled"));
                    }
                }
                if (enableProfiling) {
                    GUILayout.Label($"OnGUI:{onGuiCallCount} Total:{lastTotalTime:F2}ms", EditorStyles.miniLabel);
                    if (GUILayout.Button(L("ApplyPrefabWindow.Labels.Log"), EditorStyles.toolbarButton, GUILayout.Width(35))) {
                        LogDetailedProfiling();
                    }
                    if (GUILayout.Button("Auto", EditorStyles.toolbarButton, GUILayout.Width(40))) {
                        StartAutoLog();
                    }
                }
                GUILayout.FlexibleSpace();
            }
        }

        void StartAutoLog() {
            autoLogEnabled = true;
            autoLogStartTime = Time.realtimeSinceStartup;
            autoLogStartCallCount = onGuiCallCount;
            getThumbnailCallCount = 0;
            Debug.Log(L("ApplyPrefabWindow.Log.AutoProfilingStarted"));
        }

        void CheckAutoLog() {
            if (!autoLogEnabled) return;
            if (Time.realtimeSinceStartup - autoLogStartTime > 1f) {
                autoLogEnabled = false;
                int callsInSecond = onGuiCallCount - autoLogStartCallCount;
                Debug.Log($"[ApplyPrefabWindow Auto Profile Result]\n" +
                    $"  OnGUI calls/sec: {callsInSecond}\n" +
                    $"  Total items: {totalItemCount}\n" +
                    $"  Avg OnGUI time: {lastTotalTime:F2}ms\n" +
                    $"  DrawChangesList: {lastDrawChangesListTime:F2}ms\n" +
                    $"    - ObjOverrides: {lastObjOverridesTime:F2}ms\n" +
                    $"    - CompOverrides: {lastCompOverridesTime:F2}ms\n" +
                    $"  DrawOverrideItem: {lastDrawOverrideItemTime:F2}ms ({drawOverrideItemCount} items)\n" +
                    $"    - InlinePropertyList: {lastDrawInlinePropertyListTime:F2}ms ({drawInlinePropertyListCount} lists)\n" +
                    $"    - PropertyField: {lastPropertyFieldTime:F2}ms ({propertyFieldCount} fields)\n" +
                    $"  GroupedData: {lastGroupedDataTime:F2}ms (hit:{groupedDataCacheHit} miss:{groupedDataCacheMiss})");
            }
        }

        void LogDetailedProfiling() {
            Debug.Log($"[ApplyPrefabWindow Profiling]\n" +
                $"  OnGUI call count: {onGuiCallCount}\n" +
                $"  Header: {lastHeaderTime:F2}ms\n" +
                $"  Total: {lastTotalTime:F2}ms\n" +
                $"  DrawChangesList: {lastDrawChangesListTime:F2}ms\n" +
                $"    - ObjOverrides: {lastObjOverridesTime:F2}ms\n" +
                $"    - CompOverrides: {lastCompOverridesTime:F2}ms\n" +
                $"  DrawOverrideItem: {lastDrawOverrideItemTime:F2}ms ({drawOverrideItemCount} items)\n" +
                $"    - InlinePropertyList: {lastDrawInlinePropertyListTime:F2}ms ({drawInlinePropertyListCount} lists)\n" +
                $"    - PropertyField: {lastPropertyFieldTime:F2}ms ({propertyFieldCount} fields)\n" +
                $"  GroupedData: {lastGroupedDataTime:F2}ms (hit:{groupedDataCacheHit} miss:{groupedDataCacheMiss})");
        }
        #endregion
    }
}
#endif
