#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public class ApplyPrefabWindow : EditorWindow {
        // パフォーマンス計測
        private bool enableProfiling = false;
        private readonly System.Diagnostics.Stopwatch profilingStopwatch = new System.Diagnostics.Stopwatch( );
        private double lastHeaderTime;
        private double lastLeftPanelTime;
        private double lastRightPanelTime;
        private double lastTotalTime;

        // 詳細計測
        private int onGuiCallCount = 0;
        private double lastGetThumbnailTime;
        private int getThumbnailCallCount = 0;
        private double lastDrawChangesListTime;
        private double lastGetCacheTime;
        private double lastDrawItemsTime;
        private int totalItemCount = 0;
        private double lastSerializedObjectTime;
        private int serializedObjectCallCount = 0;
        private System.DateTime lastLogTime = System.DateTime.MinValue;

        // 詳細計測（セクション別）
        private double lastObjOverridesTime;
        private double lastCompOverridesTime;
        private double lastDrawOverrideItemTime;
        private int drawOverrideItemCount = 0;
        private double lastDrawInlinePropertyListTime;
        private int drawInlinePropertyListCount = 0;
        private double lastPropertyFieldTime;
        private int propertyFieldCount = 0;
        private double lastGroupedDataTime;
        private int groupedDataCacheHit = 0;
        private int groupedDataCacheMiss = 0;

        // UIカラー定数
        private static readonly Color APPLY_BUTTON_COLOR = new Color( 0.6f, 0.8f, 1 );
        private static readonly Color UNSELECTED_BUTTON_COLOR = Color.gray;
        private static readonly Color SELECTED_ITEM_BG_COLOR = new Color( 0.3f, 0.5f, 0.8f, 0.3f );
        private static readonly Color DETAIL_PANEL_BG_COLOR = new Color( 0.2f, 0.2f, 0.2f, 0.1f );

        // UIサイズ定数
        private const float BUTTON_WIDTH_SMALL = 50f;
        private const float BUTTON_WIDTH_MEDIUM = 100f;
        private const float BUTTON_WIDTH_LARGE = 120f;
        private const float BUTTON_HEIGHT_LARGE = 40f;
        private const float LOG_SCROLL_MAX_HEIGHT = 200f;
        private const float TOGGLE_BUTTON_WIDTH = 20f;

        // レイアウト定数
        private const float HEADER_HEIGHT = 60f;

        // アイコンサイズ定数
        private const float ICON_SIZE = 16f;
        private const float LIST_ITEM_HEIGHT = 20f;
        private const float SMALL_BUTTON_WIDTH = 20f;

        // メッセージ定数
        private const string MSG_CANNOT_APPLY_NOT_SAVED = "prefabファイルとして保存されていないオブジェクトはApplyできません。";

        Vector2 scroll;
        Vector2 scroll_log;
        List<string> log = new List<string>();

        // キャッシング用フィールド
        bool isListDirty = true;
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
        List<Component> firstComponents = new List<Component>();
        HashSet<string> ignoreComponents = new HashSet<string>();
        IEnumerable<AddedGameObject> addedObjectsList = new List<AddedGameObject>();
        IEnumerable<AddedComponent> addedComponentsList = new List<AddedComponent>();
        IEnumerable<RemovedComponent> removedComponentsList = new List<RemovedComponent>();
        IEnumerable<ObjectOverride> objectsOverridesList = new List<ObjectOverride>();
        IEnumerable<ObjectOverride> componentsOverridesList = new List<ObjectOverride>();
#if UNITY_2022_1_OR_NEWER
        IEnumerable<RemovedGameObject> removedObjectsList = new List<RemovedGameObject>();
#endif
        Dictionary<Object, List<PropertyModification>> propertyModifications = new Dictionary<Object, List<PropertyModification>>();

        // グループ化結果のキャッシュ
        class GroupedPropertyData {
            public Dictionary<string, List<string>> topLevelGroups;
            public Dictionary<string, List<PropertyModification>> relatedModsCache;
            public Dictionary<string, bool> sameValueCache; // 同値判定結果をキャッシュ
        }
        Dictionary<Object, GroupedPropertyData> groupedPropertyCache = new Dictionary<Object, GroupedPropertyData>();

        // FindPropertyキャッシュ（SerializedObjectごと）
        Dictionary<(Object, string), SerializedProperty> propertyCache = new Dictionary<(Object, string), SerializedProperty>();
        bool addGameObjects = true;
        bool addComponents = true;
        bool removeComponents = true;
        bool objectOverrides = true;
        bool componentOverrides = true;
#if UNITY_2022_1_OR_NEWER
        bool removeGameObjects = true;
#endif

        bool confirmWhenApply = true;
        bool confirmWhenRevert = true;

        // インライン展開用
        HashSet<Object> expandedOverrides = new HashSet<Object>();
        HashSet<Object> selectedOverrides = new HashSet<Object>();
        Object lastSelectedOverride;

        // 範囲選択用：描画順序を追跡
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
        bool foldoutPrefabHierarchy = true;

        // Prefab階層情報
        List<PrefabHierarchyLayer> prefabHierarchy = new List<PrefabHierarchyLayer>( );

        string prefabFilePath;
        GameObject prefabFileAsset;

        GameObject selectedObj;
        GameObject rootObj;
        PrefabAssetType prefabType;
        string prefabTypeStr;
        bool isOverwritable;


        [MenuItem( "Mizore/Prefab Utils/Apply Prefab Window" )]
        public static void ShowWindow( ) {
            var window = (ApplyPrefabWindow)EditorWindow.GetWindow(typeof(ApplyPrefabWindow));
            window.titleContent = new GUIContent( "Apply Prefab Window" );
            window.Show( );
        }

        void OnEnable( ) {
        }

        void OnDisable( ) {
        }

        public void ClearModifiedList( ) {
            firstComponents.Clear( );
            addedObjectsList = new List<AddedGameObject>( );
            addedComponentsList = new List<AddedComponent>( );
            removedComponentsList = new List<RemovedComponent>( );
            objectsOverridesList = new List<ObjectOverride>( );
            componentsOverridesList = new List<ObjectOverride>( );
#if UNITY_2022_1_OR_NEWER
            removedObjectsList = new List<RemovedGameObject>( );
#endif
            expandedOverrides.Clear( );
            selectedOverrides.Clear( );
            lastSelectedOverride = null;
            propertyModifications.Clear( );
            ClearCache( );
        }

        void ClearCache( ) {
            serializedObjectCache.Clear( );
            iconCache.Clear( );
            groupedPropertyCache.Clear( );
            propertyCache.Clear( );
            cachedAddedGameObjects = null;
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedObjectOverrides = null;
            cachedComponentOverrides = null;
#if UNITY_2022_1_OR_NEWER
            cachedRemovedGameObjects = null;
#endif
            isListDirty = true;
        }

        void MarkDirty( ) {
            isListDirty = true;
            ClearCache( );
        }

        SerializedObject GetCachedSerializedObject( Object obj ) {
            if ( obj == null ) return null;
            if ( !serializedObjectCache.TryGetValue( obj, out var cached ) ) {
                cached = new SerializedObject( obj );
                serializedObjectCache[obj] = cached;
            } else {
                cached.Update( );
            }
            return cached;
        }

        SerializedProperty GetCachedProperty( SerializedObject so, string propertyPath ) {
            if ( so == null || string.IsNullOrEmpty( propertyPath ) ) return null;
            var key = ( so.targetObject, propertyPath );
            if ( propertyCache.TryGetValue( key, out var cached ) ) {
                return cached;
            }
            var prop = so.FindProperty( propertyPath );
            propertyCache[key] = prop;
            return prop;
        }

        public void UpdateModifiedList( ) {
            if ( EditorApplication.isPlaying ) {
                ClearModifiedList( );
                return;
            }
            if ( selectedObj == null || rootObj == null ) {
                ClearModifiedList( );
                return;
            }

            // オブジェクトが変更された場合はキャッシュをクリア
            if ( cachedRootObj != rootObj || cachedSelectedObj != selectedObj ) {
                ClearCache( );
                cachedRootObj = rootObj;
                cachedSelectedObj = selectedObj;
            }

            prefabType = PrefabUtility.GetPrefabAssetType( rootObj );
            prefabTypeStr = prefabType.ToString( );
            prefabFilePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot( rootObj );
            prefabFileAsset = AssetDatabase.LoadAssetAtPath<GameObject>( prefabFilePath );
            prefabHierarchy = PrefabWindowUtility.GetPrefabHierarchy( prefabFileAsset );
            isOverwritable = prefabType == PrefabAssetType.Variant || prefabType == PrefabAssetType.Regular;
            if ( addGameObjects ) {
                addedObjectsList = PrefabUtility.GetAddedGameObjects( rootObj );
                addedObjectsList = addedObjectsList.Where( v => PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, v.instanceGameObject.transform ) );
            }
            var modifiedComponents = new List<Component>();
            if ( addComponents ) {
                addedComponentsList = PrefabUtility.GetAddedComponents( rootObj );
                addedComponentsList = addedComponentsList.Where( v => v.instanceComponent != null && PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, v.instanceComponent.transform ) );

                modifiedComponents.AddRange( addedComponentsList.Select( v => v.instanceComponent ) );
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects ) {
                removedObjectsList = PrefabUtility.GetRemovedGameObjects( rootObj );
                removedObjectsList = removedObjectsList.Where( v => PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, v.parentOfRemovedGameObjectInInstance.transform ) );
            }
#endif
            if ( removeComponents ) {
                removedComponentsList = PrefabUtility.GetRemovedComponents( rootObj );
                removedComponentsList = removedComponentsList.Where( v => PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, v.containingInstanceGameObject.transform ) );
                modifiedComponents.AddRange( removedComponentsList.Select( v => v.assetComponent ) );
            }
            if ( objectOverrides || componentOverrides ) {
                var list =  PrefabUtility.GetObjectOverrides( rootObj );
                if ( objectOverrides ) {
                    objectsOverridesList = list.Where( v => v.instanceObject is GameObject );
                    objectsOverridesList = objectsOverridesList.Where( v => PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, ( v.instanceObject as GameObject ).transform ) );
                }
                if ( componentOverrides ) {
                    componentsOverridesList = list.Where( v => v.instanceObject is Component );
                    componentsOverridesList = componentsOverridesList.Where( v => PrefabWindowUtility.IsRecursiveChild( selectedObj.transform, ( v.instanceObject as Component ).transform ) );

                    modifiedComponents.AddRange( componentsOverridesList.Select( v => v.instanceObject as Component ) );
                }
            }
            var modifications = PrefabUtility.GetPropertyModifications( rootObj );
            propertyModifications = PrefabWindowUtility.GroupPropertyModificationsByTarget( modifications );

            firstComponents = PrefabWindowUtility.GetUniqueComponentTypesSorted( modifiedComponents );

            // リストキャッシュをクリア（次回取得時に再構築）
            cachedAddedGameObjects = null;
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedObjectOverrides = null;
            cachedComponentOverrides = null;
#if UNITY_2022_1_OR_NEWER
            cachedRemovedGameObjects = null;
#endif
            isListDirty = false;
        }

        // キャッシュ付きリスト取得メソッド
        List<AddedGameObject> GetCachedAddedGameObjects( ) {
            if ( cachedAddedGameObjects == null ) {
                cachedAddedGameObjects = addedObjectsList.ToList( );
            }
            return cachedAddedGameObjects;
        }

        List<AddedComponent> GetCachedAddedComponents( ) {
            if ( cachedAddedComponents == null ) {
                cachedAddedComponents = addedComponentsList.Where( v => !ignoreComponents.Contains( v.instanceComponent.GetType( ).Name ) ).ToList( );
            }
            return cachedAddedComponents;
        }

        List<RemovedComponent> GetCachedRemovedComponents( ) {
            if ( cachedRemovedComponents == null ) {
                cachedRemovedComponents = removedComponentsList.Where( v => !ignoreComponents.Contains( v.assetComponent.GetType( ).Name ) ).ToList( );
            }
            return cachedRemovedComponents;
        }

        List<ObjectOverride> GetCachedObjectOverrides( ) {
            if ( cachedObjectOverrides == null ) {
                cachedObjectOverrides = objectsOverridesList.ToList( );
            }
            return cachedObjectOverrides;
        }

        List<ObjectOverride> GetCachedComponentOverrides( ) {
            if ( cachedComponentOverrides == null ) {
                cachedComponentOverrides = componentsOverridesList.Where( v => !ignoreComponents.Contains( v.instanceObject.GetType( ).Name ) ).ToList( );
            }
            return cachedComponentOverrides;
        }

#if UNITY_2022_1_OR_NEWER
        List<RemovedGameObject> GetCachedRemovedGameObjects( ) {
            if ( cachedRemovedGameObjects == null ) {
                cachedRemovedGameObjects = removedObjectsList.ToList( );
            }
            return cachedRemovedGameObjects;
        }
#endif

        enum ModifyMode {
            Apply, Revert, RevertSameValue
        }
        void ModifyPrefab( ModifyMode mode ) {
            switch ( mode ) {
                case ModifyMode.Apply:
                    var prefabFilrPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot( rootObj );
                    Debug.Log( "Prefab FilrPath: " + prefabFilrPath );
                    log.Add( "Apply Start: " + selectedObj );
                    log.Add( "Prefab FilrPath: " + prefabFilrPath );
                    break;
                case ModifyMode.Revert:
                    log.Add( "Revert Start: " + selectedObj );
                    break;
                case ModifyMode.RevertSameValue:
                    log.Add( "Revert Same Value Start: " + selectedObj );
                    break;
            }
            UpdateModifiedList( );
            if ( addGameObjects && mode != ModifyMode.RevertSameValue ) {
                log.Add( "- AddGameObjects" );
                foreach ( var item in addedObjectsList ) {
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.instanceGameObject.ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.instanceGameObject.ToString( ) );
                            item.Revert( );
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
            if ( addComponents && mode != ModifyMode.RevertSameValue ) {
                log.Add( "- AddComponents" );
                foreach ( var item in addedComponentsList ) {
                    if ( ignoreComponents.Contains( item.instanceComponent.GetType( ).Name ) ) {
                        continue;
                    }
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.instanceComponent.GetType( ).ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.instanceComponent.GetType( ).ToString( ) );
                            item.Revert( );
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects && mode != ModifyMode.RevertSameValue ) {
                log.Add( "- RemoveGameObjects" );
                foreach ( var item in removedObjectsList ) {
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.parentOfRemovedGameObjectInInstance.ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.parentOfRemovedGameObjectInInstance.ToString( ) );
                            item.Revert( );
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
#endif
            if ( removeComponents && mode != ModifyMode.RevertSameValue ) {
                log.Add( "- RemoveComponents" );
                foreach ( var item in removedComponentsList ) {
                    if ( ignoreComponents.Contains( item.assetComponent.GetType( ).Name ) ) {
                        continue;
                    }
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.assetComponent.GetType( ).ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.assetComponent.GetType( ).ToString( ) );
                            item.Revert( );
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
            if ( objectOverrides ) {
                log.Add( "- ObjectOverrides" );
                foreach ( var item in objectsOverridesList ) {
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.instanceObject.ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.instanceObject.ToString( ) );
                            item.Revert( );
                            break;
                        case ModifyMode.RevertSameValue:
                            bool wasReverted = RevertSameValue( item );
                            if ( wasReverted ) {
                                log.Add( item.instanceObject.ToString( ) );
                            }
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
            if ( componentOverrides ) {
                log.Add( "- ComponentOverrides" );
                foreach ( var item in componentsOverridesList ) {
                    if ( ignoreComponents.Contains( item.instanceObject.GetType( ).Name ) ) {
                        continue;
                    }
                    switch ( mode ) {
                        case ModifyMode.Apply:
                            log.Add( item.instanceObject.ToString( ) );
                            item.Apply( );
                            break;
                        case ModifyMode.Revert:
                            log.Add( item.instanceObject.ToString( ) );
                            item.Revert( );
                            break;
                        case ModifyMode.RevertSameValue:
                            bool wasComponentReverted = RevertSameValue( item );
                            if ( wasComponentReverted ) {
                                log.Add( item.instanceObject.ToString( ) );
                            }
                            break;
                    }
                }
                UpdateModifiedList( );
                log.Add( "" );
            }
            if ( mode == ModifyMode.Apply ) {
                Debug.Log( "Apply Finished" );
                log.Add( "Apply Finished" );
            } else {
                Debug.Log( "Revert Finished" );
                log.Add( "Revert Finished" );
            }
        }
        bool DrawApplyButtonGUI( ) {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            bool clicked;
            using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                clicked = GUILayout.Button( "Apply", GUILayout.Width( BUTTON_WIDTH_SMALL ) );
            }
            GUI.backgroundColor = tempColor;
            return clicked;
        }

        bool ApplyButton( Object target, PrefabOverride item ) {
            if ( !DrawApplyButtonGUI( ) ) {
                return false;
            }
            if ( confirmWhenApply ) {
                if ( !EditorUtility.DisplayDialog( "Apply", $"以下の値をPrefabに Apply してもよろしいですか？\nAre you sure you want to APPLY value to Prefab?\n\n{target}", "Apply", "No" ) ) {
                    return false;
                }
            }
            item.Apply( );
            UpdateModifiedList( );
            return true;
        }

        bool RevertButton( Object target, PrefabOverride item ) {
            if ( !GUILayout.Button( "Revert", GUILayout.Width( BUTTON_WIDTH_SMALL ) ) ) {
                return false;
            }
            if ( confirmWhenRevert ) {
                if ( !EditorUtility.DisplayDialog( "", $"以下のオブジェクトをRevertしてもよろしいですか？\nAre you sure you want to Revert value?\n\n{target}", "Yes", "No" ) ) {
                    return false;
                }
            }
            item.Revert( );
            UpdateModifiedList( );
            return true;
        }

        bool ApplyButton( SerializedProperty prop, string prefabPath ) {
            if ( !DrawApplyButtonGUI( ) ) {
                return false;
            }
            if ( confirmWhenApply ) {
                var objName = prop.serializedObject.targetObject.name;
                if ( !EditorUtility.DisplayDialog( "Apply", $"以下の値をPrefabに Apply してもよろしいですか？\nAre you sure you want to APPLY value to Prefab?\n\n{objName}.{prop.name}", "Apply", "No" ) ) {
                    return false;
                }
            }
            PrefabUtility.ApplyPropertyOverride( prop, prefabPath, InteractionMode.UserAction );
            UpdateModifiedList( );
            return true;
        }

        bool RevertButton( SerializedProperty prop ) {
            if ( !GUILayout.Button( "Revert", GUILayout.Width( BUTTON_WIDTH_SMALL ) ) ) {
                return false;
            }
            if ( confirmWhenRevert ) {
                var objName = prop.serializedObject.targetObject.name;
                if ( !EditorUtility.DisplayDialog( "", $"以下の値をRevertしてもよろしいですか？\nAre you sure you want to Revert value?\n\n{objName}.{prop.name}", "Yes", "No" ) ) {
                    return false;
                }
            }
            PrefabUtility.RevertPropertyOverride( prop, InteractionMode.UserAction );
            UpdateModifiedList( );
            return true;
        }
        static readonly GUIContent RevertSameValueContent = new GUIContent( "Revert Same Value", "prefabファイルと同じ値をRevertします" );

        bool RevertSameValueButton( ObjectOverride item ) {
            if ( !GUILayout.Button( RevertSameValueContent, GUILayout.Width( BUTTON_WIDTH_LARGE ) ) ) {
                return false;
            }
            var sameValues = GetSameValues( item );
            if ( sameValues == null || sameValues.Count == 0 ) {
                Debug.Log( "Revert可能な値がありません" );
                return false;
            }
            if ( confirmWhenRevert ) {
                var sb = new System.Text.StringBuilder( );
                foreach ( var v in sameValues ) {
                    sb.AppendLine( v.propertyPath );
                }
                if ( !EditorUtility.DisplayDialog( "", $"以下の値をRevertしてもよろしいですか？\nAre you sure you want to Revert value?\n\n{sb.ToString( )}", "Yes", "No" ) ) {
                    return false;
                }
            }
            RevertSameValue( item );
            return true;
        }
        bool RevertSameValueButton( SerializedObject instance, SerializedObject original, PropertyModification modification ) {
            if ( !GUILayout.Button( RevertSameValueContent, GUILayout.Width( BUTTON_WIDTH_LARGE ) ) ) {
                return false;
            }
            var instanceProp = instance.FindProperty( modification.propertyPath );
            var assetProp = original.FindProperty( modification.propertyPath );
            if ( instanceProp == null || assetProp == null ) {
                return false;
            }
            if ( !SerializedProperty.DataEquals( instanceProp, assetProp ) ) {
                Debug.Log( "Revert可能な値がありません" );
                return false;
            }
            if ( confirmWhenRevert ) {
                if ( !EditorUtility.DisplayDialog( "", $"以下の値をRevertしてもよろしいですか？\nAre you sure you want to Revert value?\n\n{modification.propertyPath}", "Yes", "No" ) ) {
                    return false;
                }
            }
            PrefabUtility.RevertPropertyOverride( instanceProp, InteractionMode.UserAction );
            return true;
        }
        void Update( ) {
            if ( EditorApplication.isPlaying ) {
                return;
            }
            var prev_selectedObj = selectedObj;
            selectedObj = Selection.activeGameObject;
            if ( prev_selectedObj != selectedObj ) {
                if ( selectedObj != null ) {
                    rootObj = PrefabUtility.GetNearestPrefabInstanceRoot( selectedObj );
                }
                UpdateModifiedList( );
                Repaint( );
            }
        }
        void OnHierarchyChange( ) {
            UpdateModifiedList( );
            Repaint( );
        }
        private void OnFocus( ) {
            UpdateModifiedList( );
        }
        List<SerializedProperty> GetSameValues( ObjectOverride componentOverride ) {
            return PrefabWindowUtility.GetSameValueProperties( componentOverride, propertyModifications );
        }
        bool RevertSameValue( ObjectOverride componentOverride ) {
            var sameValues = GetSameValues( componentOverride );
            if ( sameValues == null || sameValues.Count == 0 ) {
                return false;
            }
            foreach ( var item in sameValues ) {
                PrefabUtility.RevertPropertyOverride( item, InteractionMode.UserAction );
            }
            UpdateModifiedList( );
            return true;
        }

        #region Draw Methods
        void DrawConfirmOptions( ) {
            confirmWhenApply = EditorGUILayout.Toggle( "Confirm When Apply", confirmWhenApply );
            confirmWhenRevert = EditorGUILayout.Toggle( "Confirm When Revert", confirmWhenRevert );
        }

        void DrawComponentFilter( ) {
            if ( !firstComponents.Any( ) ) {
                return;
            }
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                EditorGUILayout.LabelField( "Components:", EditorStyles.boldLabel );
                if ( ignoreComponents.Count != 0 ) {
                    if ( GUILayout.Button( "Reset Selection", GUILayout.Width( BUTTON_WIDTH_MEDIUM ) ) ) {
                        ignoreComponents.Clear( );
                        ClearFilteredListCache( );
                    }
                }
            }
            foreach ( var item in firstComponents ) {
                var rect = EditorGUILayout.GetControlRect( GUILayout.Height( EditorGUIUtility.singleLineHeight ) );
                var width = rect.width;

                var icon = GetMiniThumbnailProfiled(item);
                var iconRect = new Rect( rect.x, rect.y, ICON_SIZE, ICON_SIZE );
                if ( icon != null ) {
                    GUI.DrawTexture( iconRect, icon, ScaleMode.ScaleToFit );
                }

                rect.x += ICON_SIZE + 2;
                rect.width = width - ICON_SIZE - 2;
                var componentName = item.GetType( ).Name;
                EditorGUI.BeginChangeCheck( );
                var isComponentEnabled = EditorGUI.Toggle( rect, componentName, !ignoreComponents.Contains( componentName ) );
                if ( EditorGUI.EndChangeCheck( ) ) {
                    if ( isComponentEnabled ) {
                        if ( ignoreComponents.Contains( componentName ) ) {
                            ignoreComponents.Remove( componentName );
                        }
                    } else {
                        ignoreComponents.Add( componentName );
                    }
                    ClearFilteredListCache( );
                }
            }
        }

        void ClearFilteredListCache( ) {
            cachedAddedComponents = null;
            cachedRemovedComponents = null;
            cachedComponentOverrides = null;
        }

        #region Split Layout Methods
        void DrawHeader( ) {
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                if ( GUILayout.Button( "Refresh", GUILayout.Width( BUTTON_WIDTH_MEDIUM ) ) ) {
                    UpdateModifiedList( );
                }
                GUILayout.FlexibleSpace( );
            }
            DrawPrefabInfoCompact( );
        }

        void DrawPrefabInfoCompact( ) {
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                var rootIcon = GetMiniThumbnailProfiled( rootObj );
                EditorGUILayout.LabelField( new GUIContent( "Root:", rootIcon ), GUILayout.Width( 50 ) );
                if ( GUILayout.Button( rootObj.name, EditorStyles.miniButton, GUILayout.MaxWidth( 150 ) ) ) {
                    EditorGUIUtility.PingObject( rootObj );
                    Selection.activeObject = rootObj;
                }

                var prefabIcon = EditorGUIUtility.IconContent( "Prefab Icon" ).image;
                EditorGUILayout.LabelField( new GUIContent( "Prefab:", prefabIcon ), GUILayout.Width( 60 ) );
                if ( GUILayout.Button( System.IO.Path.GetFileName( prefabFilePath ), EditorStyles.miniButton, GUILayout.MaxWidth( 150 ) ) ) {
                    EditorGUIUtility.PingObject( prefabFileAsset );
                }

                EditorGUILayout.LabelField( $"({prefabTypeStr})", GUILayout.Width( 80 ) );
            }

            // Prefab Variant階層表示（2層以上の場合のみ）
            if ( prefabHierarchy.Count > 1 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    EditorGUILayout.LabelField( "Hierarchy:", GUILayout.Width( 70 ) );
                    for ( int i = 0; i < prefabHierarchy.Count; i++ ) {
                        var layer = prefabHierarchy[i];
                        var typeLabel = PrefabWindowUtility.GetPrefabTypeShortName( layer.type );
                        var isLast = ( i == prefabHierarchy.Count - 1 );
                        var style = isLast ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel;
                        EditorGUILayout.LabelField( $"[{typeLabel}] {layer.prefabAsset.name}", style, GUILayout.Width( 120 ) );
                        if ( !isLast ) {
                            EditorGUILayout.LabelField( "→", GUILayout.Width( 20 ) );
                        }
                    }
                    GUILayout.FlexibleSpace( );
                }
            }
        }

        void DrawMainPanel( float height ) {
            using ( new EditorGUILayout.VerticalScope( GUILayout.Height( height ) ) ) {
                // 上部：フィルターと設定（横並び）
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    // フィルター
                    using ( new EditorGUILayout.VerticalScope( GUILayout.Width( 200 ) ) ) {
                        DrawFilterTogglesCompact( );
                    }

                    // 確認オプション
                    using ( new EditorGUILayout.VerticalScope( GUILayout.Width( 200 ) ) ) {
                        DrawConfirmOptions( );
                    }

                    GUILayout.FlexibleSpace( );

                    // アクションボタン（右端）
                    using ( new EditorGUILayout.VerticalScope( GUILayout.Width( 180 ) ) ) {
                        DrawActionButtonsInline( );
                    }
                }

                PrefabWindowUtility.DrawSeparator( );

                // コンポーネントフィルター（折りたたみ可能）
                if ( firstComponents.Any( ) ) {
                    foldoutComponentFilter = EditorGUILayout.Foldout( foldoutComponentFilter, $"Component Filter ({firstComponents.Count})", true );
                    if ( foldoutComponentFilter ) {
                        DrawComponentFilter( );
                    }
                    PrefabWindowUtility.DrawSeparator( );
                }

                // 展開操作バー
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    if ( GUILayout.Button( "Expand All", EditorStyles.miniButtonLeft, GUILayout.Width( 80 ) ) ) {
                        ExpandAllOverrides( );
                    }
                    if ( GUILayout.Button( "Collapse All", EditorStyles.miniButtonRight, GUILayout.Width( 80 ) ) ) {
                        CollapseAllOverrides( );
                    }
                    GUILayout.FlexibleSpace( );
                    if ( selectedOverrides.Count > 0 ) {
                        EditorGUILayout.LabelField( $"Selected: {selectedOverrides.Count}", EditorStyles.miniLabel, GUILayout.Width( 80 ) );
                    }
                }

                // 変更一覧（メインエリア）
                scroll = EditorGUILayout.BeginScrollView( scroll );
                HandleKeyboardNavigation( );
                DrawChangesList( );
                EditorGUILayout.EndScrollView( );

                // ログセクション（下部）
                DrawLogSectionCompact( );
            }
        }

        bool foldoutComponentFilter = false;

        void ExpandAllOverrides( ) {
            var objList = objectOverrides ? GetCachedObjectOverrides( ) : null;
            var compList = componentOverrides ? GetCachedComponentOverrides( ) : null;
            if ( objList != null ) {
                foreach ( var item in objList ) {
                    expandedOverrides.Add( item.instanceObject );
                }
            }
            if ( compList != null ) {
                foreach ( var item in compList ) {
                    expandedOverrides.Add( item.instanceObject );
                }
            }
        }

        void CollapseAllOverrides( ) {
            expandedOverrides.Clear( );
        }

        void HandleKeyboardNavigation( ) {
            var e = Event.current;
            if ( e.type != EventType.KeyDown ) return;
            if ( selectedOverrides.Count == 0 ) return;

            if ( e.keyCode == KeyCode.RightArrow ) {
                // →キー：選択中の項目を展開
                foreach ( var obj in selectedOverrides ) {
                    expandedOverrides.Add( obj );
                }
                e.Use( );
                Repaint( );
            } else if ( e.keyCode == KeyCode.LeftArrow ) {
                // ←キー：選択中の項目を折りたたみ
                foreach ( var obj in selectedOverrides ) {
                    expandedOverrides.Remove( obj );
                }
                e.Use( );
                Repaint( );
            }
        }

        void HandleOverrideSelection( Object obj, Event e ) {
            if ( e.control || e.command ) {
                // Ctrl/Cmd + クリック：トグル選択
                if ( selectedOverrides.Contains( obj ) ) {
                    selectedOverrides.Remove( obj );
                } else {
                    selectedOverrides.Add( obj );
                }
            } else if ( e.shift && lastSelectedOverride != null ) {
                // Shift + クリック：描画順序に基づく範囲選択
                int startIdx = displayedOverrideOrder.IndexOf( lastSelectedOverride );
                int endIdx = displayedOverrideOrder.IndexOf( obj );
                if ( startIdx >= 0 && endIdx >= 0 ) {
                    int minIdx = Mathf.Min( startIdx, endIdx );
                    int maxIdx = Mathf.Max( startIdx, endIdx );
                    for ( int i = minIdx; i <= maxIdx; i++ ) {
                        selectedOverrides.Add( displayedOverrideOrder[i] );
                    }
                } else {
                    // フォールバック：単に追加
                    selectedOverrides.Add( obj );
                }
            } else {
                // 通常クリック：単一選択
                selectedOverrides.Clear( );
                selectedOverrides.Add( obj );
            }
            lastSelectedOverride = obj;
        }

        void DrawActionButtonsInline( ) {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                if ( GUILayout.Button( "Apply All", GUILayout.Height( 24 ) ) ) {
                    if ( EditorUtility.DisplayDialog( "Apply", "Apply all changes to Prefab?", "Apply", "No" ) ) {
                        log.Clear( );
                        ModifyPrefab( ModifyMode.Apply );
                    }
                }
            }
            GUI.backgroundColor = tempColor;

            using ( new EditorGUILayout.HorizontalScope( ) ) {
                if ( GUILayout.Button( "Revert All" ) ) {
                    if ( EditorUtility.DisplayDialog( "Revert", "Revert all changes?", "Yes", "No" ) ) {
                        log.Clear( );
                        ModifyPrefab( ModifyMode.Revert );
                    }
                }
                if ( GUILayout.Button( "Revert Same" ) ) {
                    if ( EditorUtility.DisplayDialog( "Revert Same", "Revert same value?", "Yes", "No" ) ) {
                        log.Clear( );
                        ModifyPrefab( ModifyMode.RevertSameValue );
                    }
                }
            }
        }

        void DrawFilterTogglesCompact( ) {
            EditorGUILayout.LabelField( "Filter", EditorStyles.boldLabel );
            EditorGUI.BeginChangeCheck( );
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                addGameObjects = GUILayout.Toggle( addGameObjects, "Add", EditorStyles.miniButtonLeft, GUILayout.Width( 40 ) );
                addComponents = GUILayout.Toggle( addComponents, "Comp", EditorStyles.miniButtonMid, GUILayout.Width( 45 ) );
#if UNITY_2022_1_OR_NEWER
                removeGameObjects = GUILayout.Toggle( removeGameObjects, "RemGO", EditorStyles.miniButtonMid, GUILayout.Width( 55 ) );
#endif
                removeComponents = GUILayout.Toggle( removeComponents, "RemC", EditorStyles.miniButtonRight, GUILayout.Width( 45 ) );
            }
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                objectOverrides = GUILayout.Toggle( objectOverrides, "ObjOver", EditorStyles.miniButtonLeft, GUILayout.Width( 60 ) );
                componentOverrides = GUILayout.Toggle( componentOverrides, "CompOver", EditorStyles.miniButtonRight, GUILayout.Width( 65 ) );
            }
            if ( EditorGUI.EndChangeCheck( ) ) {
                UpdateModifiedList( );
            }
        }

        void DrawChangesList( ) {
            var changesListStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;

            // 範囲選択用：描画順序をリセット
            displayedOverrideOrder.Clear( );

            // キャッシュされたリストを使用してカウント
            var addedGOList = addGameObjects ? GetCachedAddedGameObjects( ) : null;
            var addedCompList = addComponents ? GetCachedAddedComponents( ) : null;
            var removedCompList = removeComponents ? GetCachedRemovedComponents( ) : null;
            var objOverrideList = objectOverrides ? GetCachedObjectOverrides( ) : null;
            var compOverrideList = componentOverrides ? GetCachedComponentOverrides( ) : null;
#if UNITY_2022_1_OR_NEWER
            var removedGOList = removeGameObjects ? GetCachedRemovedGameObjects( ) : null;
#endif

            if ( changesListStopwatch != null ) {
                lastGetCacheTime = changesListStopwatch.Elapsed.TotalMilliseconds;
            }

            int totalCount = 0;
            if ( addedGOList != null ) totalCount += addedGOList.Count;
            if ( addedCompList != null ) totalCount += addedCompList.Count;
#if UNITY_2022_1_OR_NEWER
            if ( removedGOList != null ) totalCount += removedGOList.Count;
#endif
            if ( removedCompList != null ) totalCount += removedCompList.Count;
            if ( objOverrideList != null ) totalCount += objOverrideList.Count;
            if ( compOverrideList != null ) totalCount += compOverrideList.Count;
            totalItemCount = totalCount;

            EditorGUILayout.LabelField( $"Changes ({totalCount})", EditorStyles.boldLabel );

            // Added GameObjects
            if ( addedGOList != null && addedGOList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutAddedGameObjects = EditorGUILayout.Foldout( foldoutAddedGameObjects, $"Added GameObjects ({addedGOList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons( "Added GameObjects", addedGOList, null );
                }
                if ( foldoutAddedGameObjects ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in addedGOList ) {
                        DrawChangeListItem( item.instanceGameObject, item.instanceGameObject, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Added Components
            if ( addedCompList != null && addedCompList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutAddedComponents = EditorGUILayout.Foldout( foldoutAddedComponents, $"Added Components ({addedCompList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons( "Added Components", addedCompList, null );
                }
                if ( foldoutAddedComponents ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in addedCompList ) {
                        DrawChangeListItem( item.instanceComponent, item.instanceComponent, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }

#if UNITY_2022_1_OR_NEWER
            // Removed GameObjects
            if ( removedGOList != null && removedGOList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutRemovedGameObjects = EditorGUILayout.Foldout( foldoutRemovedGameObjects, $"Removed GameObjects ({removedGOList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons( "Removed GameObjects", removedGOList, null );
                }
                if ( foldoutRemovedGameObjects ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in removedGOList ) {
                        DrawChangeListItem( item.assetGameObject, item.assetGameObject, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }
#endif

            // Removed Components
            if ( removedCompList != null && removedCompList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutRemovedComponents = EditorGUILayout.Foldout( foldoutRemovedComponents, $"Removed Components ({removedCompList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons( "Removed Components", removedCompList, null );
                }
                if ( foldoutRemovedComponents ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in removedCompList ) {
                        DrawChangeListItem( item.assetComponent, item.assetComponent, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Object Overrides
            var objOverridesStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;
            if ( objOverrideList != null && objOverrideList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutObjectOverrides = EditorGUILayout.Foldout( foldoutObjectOverrides, $"Object Overrides ({objOverrideList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons<PrefabOverride>( "Object Overrides", null, objOverrideList );
                }
                if ( foldoutObjectOverrides ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in objOverrideList ) {
                        DrawOverrideItemWithInlineExpand( item );
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if ( objOverridesStopwatch != null ) {
                lastObjOverridesTime = objOverridesStopwatch.Elapsed.TotalMilliseconds;
            }

            // Component Overrides
            var compOverridesStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;
            if ( compOverrideList != null && compOverrideList.Count > 0 ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    foldoutComponentOverrides = EditorGUILayout.Foldout( foldoutComponentOverrides, $"Component Overrides ({compOverrideList.Count})", true );
                    GUILayout.FlexibleSpace( );
                    DrawSectionApplyRevertButtons<PrefabOverride>( "Component Overrides", null, compOverrideList );
                }
                if ( foldoutComponentOverrides ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in compOverrideList ) {
                        DrawOverrideItemWithInlineExpand( item );
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if ( compOverridesStopwatch != null ) {
                lastCompOverridesTime = compOverridesStopwatch.Elapsed.TotalMilliseconds;
            }

            if ( changesListStopwatch != null ) {
                lastDrawChangesListTime = changesListStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        void DrawSectionApplyRevertButtons<T>( string sectionName, List<T> prefabOverrideList, List<ObjectOverride> objectOverrideList ) where T : PrefabOverride {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                if ( GUILayout.Button( "A", EditorStyles.miniButtonLeft, GUILayout.Width( SMALL_BUTTON_WIDTH ) ) ) {
                    if ( !confirmWhenApply || EditorUtility.DisplayDialog( "Apply", $"Apply all {sectionName}?", "Apply", "No" ) ) {
                        ApplySection( prefabOverrideList, objectOverrideList );
                    }
                }
            }
            GUI.backgroundColor = tempColor;

            if ( GUILayout.Button( "R", EditorStyles.miniButtonRight, GUILayout.Width( SMALL_BUTTON_WIDTH ) ) ) {
                if ( !confirmWhenRevert || EditorUtility.DisplayDialog( "Revert", $"Revert all {sectionName}?", "Yes", "No" ) ) {
                    RevertSection( prefabOverrideList, objectOverrideList );
                }
            }
        }

        void ApplySection<T>( List<T> prefabOverrideList, List<ObjectOverride> objectOverrideList ) where T : PrefabOverride {
            if ( prefabOverrideList != null ) {
                foreach ( var item in prefabOverrideList ) {
                    item.Apply( );
                }
            }
            if ( objectOverrideList != null ) {
                foreach ( var item in objectOverrideList ) {
                    item.Apply( );
                }
            }
            UpdateModifiedList( );
        }

        void RevertSection<T>( List<T> prefabOverrideList, List<ObjectOverride> objectOverrideList ) where T : PrefabOverride {
            if ( prefabOverrideList != null ) {
                foreach ( var item in prefabOverrideList ) {
                    item.Revert( );
                }
            }
            if ( objectOverrideList != null ) {
                foreach ( var item in objectOverrideList ) {
                    item.Revert( );
                }
            }
            UpdateModifiedList( );
        }

        void DrawChangeListItem( Object displayObj, Object targetObj, PrefabOverride overrideItem ) {
            DrawListItemBase( displayObj, false, ( ) => {
                EditorGUIUtility.PingObject( displayObj );
            }, ( ) => {
                if ( !confirmWhenApply || EditorUtility.DisplayDialog( "Apply", $"Apply?\n\n{targetObj}", "Apply", "No" ) ) {
                    overrideItem.Apply( );
                    UpdateModifiedList( );
                }
            }, ( ) => {
                if ( !confirmWhenRevert || EditorUtility.DisplayDialog( "Revert", $"Revert?\n\n{targetObj}", "Yes", "No" ) ) {
                    overrideItem.Revert( );
                    UpdateModifiedList( );
                }
            } );
        }

        void DrawOverrideItemWithInlineExpand( ObjectOverride item ) {
            var itemStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;
            if ( enableProfiling ) drawOverrideItemCount++;
            var obj = item.instanceObject;

            // 範囲選択用：描画順序を記録
            displayedOverrideOrder.Add( obj );

            bool isExpanded = expandedOverrides.Contains( obj );
            bool isSelected = selectedOverrides.Contains( obj );

            // プロパティ数を取得
            var original = item.GetAssetObject( );
            int propCount = 0;
            if ( propertyModifications.TryGetValue( original, out var modList ) ) {
                propCount = modList.Count;
            }

            // ヘッダー行
            var rect = GUILayoutUtility.GetRect( 0, LIST_ITEM_HEIGHT + 4, GUILayout.ExpandWidth( true ) );
            var indentOffset = EditorGUI.indentLevel * 15f;
            rect.x += indentOffset;
            rect.width -= indentOffset;

            // 背景（選択状態を優先表示）
            if ( isSelected ) {
                EditorGUI.DrawRect( rect, SELECTED_ITEM_BG_COLOR );
            } else if ( isExpanded ) {
                EditorGUI.DrawRect( rect, new Color( 0.25f, 0.25f, 0.25f, 0.3f ) );
            }
            GUI.Box( rect, GUIContent.none, EditorStyles.helpBox );

            var innerRect = new Rect( rect.x + 4, rect.y + 2, rect.width - 8, LIST_ITEM_HEIGHT );

            // 折りたたみ矢印
            var foldoutRect = new Rect( innerRect.x, innerRect.y, 16, LIST_ITEM_HEIGHT );
            if ( propCount > 0 ) {
                var arrow = isExpanded ? "▼" : "▶";
                if ( GUI.Button( foldoutRect, arrow, EditorStyles.label ) ) {
                    if ( isExpanded ) {
                        expandedOverrides.Remove( obj );
                    } else {
                        expandedOverrides.Add( obj );
                    }
                }
            }

            // アイコン
            var iconRect = new Rect( foldoutRect.xMax + 2, innerRect.y, ICON_SIZE, ICON_SIZE );
            var icon = GetMiniThumbnailProfiled( obj );
            if ( icon != null ) {
                GUI.DrawTexture( iconRect, icon, ScaleMode.ScaleToFit );
            }

            // ボタン（右端から配置）
            var buttonR = new Rect( innerRect.xMax - SMALL_BUTTON_WIDTH, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT );
            var buttonA = new Rect( buttonR.x - SMALL_BUTTON_WIDTH - 2, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT );

            // ラベル（クリックで選択、ダブルクリックで展開トグル）
            var labelRect = new Rect( iconRect.xMax + 4, innerRect.y, buttonA.x - iconRect.xMax - 8, LIST_ITEM_HEIGHT );
            var labelText = propCount > 0 ? $"{obj.name} ({propCount})" : obj.name;

            var e = Event.current;
            if ( e.type == EventType.MouseDown && labelRect.Contains( e.mousePosition ) ) {
                if ( e.clickCount == 2 && propCount > 0 ) {
                    // ダブルクリック：展開トグル
                    if ( isExpanded ) {
                        expandedOverrides.Remove( obj );
                    } else {
                        expandedOverrides.Add( obj );
                    }
                } else {
                    // シングルクリック：選択とping
                    HandleOverrideSelection( obj, e );
                    EditorGUIUtility.PingObject( obj );
                }
                e.Use( );
                Repaint( );
            }
            GUI.Label( labelRect, labelText );

            // Apply/Revertボタン
            if ( GUI.Button( buttonA, "A" ) ) {
                ApplyButton( obj, item );
            }
            if ( GUI.Button( buttonR, "R" ) ) {
                RevertButton( obj, item );
            }

            // 展開時：プロパティ一覧を表示
            if ( isExpanded && propCount > 0 ) {
                DrawInlinePropertyList( item, original, modList );
            }

            if ( itemStopwatch != null ) {
                lastDrawOverrideItemTime += itemStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        static readonly string[] ChildSuffixes = new[] { ".x", ".y", ".z", ".w", ".r", ".g", ".b", ".a",
            ".Array.size", ".Array.data[" };

        GroupedPropertyData GetOrCreateGroupedPropertyData( ObjectOverride item, Object original, List<PropertyModification> modList ) {
            var groupedStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;

            if ( groupedPropertyCache.TryGetValue( original, out var cached ) ) {
                if ( enableProfiling ) groupedDataCacheHit++;
                if ( groupedStopwatch != null ) lastGroupedDataTime += groupedStopwatch.Elapsed.TotalMilliseconds;
                return cached;
            }
            if ( enableProfiling ) groupedDataCacheMiss++;

            // 親プロパティでグループ化（.x, .y, .z, .w などを統合）
            var groupedPaths = GroupPropertyPaths( modList );
            // 最上位の親でさらにグループ化
            var topLevelGroups = GroupByTopLevelParent( groupedPaths );

            // relatedModsも事前計算してキャッシュ
            var relatedModsCache = new Dictionary<string, List<PropertyModification>>( );
            foreach ( var kvp in topLevelGroups ) {
                foreach ( var path in kvp.Value ) {
                    if ( !relatedModsCache.ContainsKey( path ) ) {
                        relatedModsCache[path] = GetRelatedMods( path, modList );
                    }
                }
            }

            // 同値判定結果を事前計算してキャッシュ
            var sameValueCache = new Dictionary<string, bool>( );
            var instanceSO = GetCachedSerializedObject( item.instanceObject );
            var originalSO = GetCachedSerializedObject( original );
            foreach ( var kvp in relatedModsCache ) {
                sameValueCache[kvp.Key] = CheckAllPropertiesSame( instanceSO, originalSO, kvp.Value );
            }

            cached = new GroupedPropertyData {
                topLevelGroups = topLevelGroups,
                relatedModsCache = relatedModsCache,
                sameValueCache = sameValueCache
            };
            groupedPropertyCache[original] = cached;
            if ( groupedStopwatch != null ) lastGroupedDataTime += groupedStopwatch.Elapsed.TotalMilliseconds;
            return cached;
        }

        void DrawInlinePropertyList( ObjectOverride item, Object original, List<PropertyModification> modList ) {
            var inlineListStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;
            if ( enableProfiling ) drawInlinePropertyListCount++;
            EditorGUI.indentLevel++;

            // キャッシュからグループ化データを取得
            var groupedData = GetOrCreateGroupedPropertyData( item, original, modList );
            var topLevelGroups = groupedData.topLevelGroups;
            var relatedModsCache = groupedData.relatedModsCache;
            var sameValueCache = groupedData.sameValueCache;

            foreach ( var kvp in topLevelGroups ) {
                var parentName = kvp.Key;
                var childPaths = kvp.Value;

                // 子が1つだけで、親と同じパスの場合は直接表示
                if ( childPaths.Count == 1 && childPaths[0] == parentName ) {
                    var relatedMods = relatedModsCache[parentName];
                    var isSame = sameValueCache.TryGetValue( parentName, out var s ) && s;
                    DrawInlinePropertyItem( item, original, parentName, parentName, relatedMods, isSame );
                    continue;
                }

                // 親プロパティのヘッダー（常に展開、foldoutなし）
                EditorGUILayout.LabelField( $"{parentName} ({childPaths.Count})", EditorStyles.boldLabel );
                EditorGUI.indentLevel++;

                foreach ( var path in childPaths ) {
                    var displayName = GetPropertyDisplayName( path, item.instanceObject );
                    var relatedMods = relatedModsCache[path];
                    var isSame = sameValueCache.TryGetValue( path, out var s ) && s;
                    DrawInlinePropertyItem( item, original, path, displayName, relatedMods, isSame );
                }

                EditorGUI.indentLevel--;
            }
            EditorGUI.indentLevel--;

            if ( inlineListStopwatch != null ) {
                lastDrawInlinePropertyListTime += inlineListStopwatch.Elapsed.TotalMilliseconds;
            }
        }

        List<PropertyModification> GetRelatedMods( string path, List<PropertyModification> modList ) {
            var result = new List<PropertyModification>( );
            foreach ( var mod in modList ) {
                if ( mod.propertyPath == path ) {
                    result.Add( mod );
                } else if ( mod.propertyPath.StartsWith( path ) ) {
                    // グループ化対象のサフィックス（.x, .y, .z等）にマッチする場合のみ追加
                    var remaining = mod.propertyPath.Substring( path.Length );
                    foreach ( var suffix in ChildSuffixes ) {
                        if ( suffix == ".Array.data[" ) {
                            if ( remaining.StartsWith( suffix ) ) {
                                result.Add( mod );
                                break;
                            }
                        } else if ( remaining == suffix ) {
                            result.Add( mod );
                            break;
                        }
                    }
                }
            }
            return result;
        }

        HashSet<string> GroupPropertyPaths( List<PropertyModification> modList ) {
            var result = new HashSet<string>( );

            foreach ( var mod in modList ) {
                var path = mod.propertyPath;

                // Vector/Colorのコンポーネント（.x, .y, .z等）を親にグループ化
                var vectorParent = GetParentPropertyPath( path, ChildSuffixes );
                if ( vectorParent != null ) {
                    if ( !result.Contains( vectorParent ) ) {
                        result.Add( vectorParent );
                    }
                } else if ( !IsChildOfExisting( path, result, ChildSuffixes ) ) {
                    // 既存の親の子でなければ追加
                    result.Add( path );
                }
            }
            return result;
        }

        /// <summary>
        /// プロパティパスを最上位の親でグループ化して返す
        /// </summary>
        Dictionary<string, List<string>> GroupByTopLevelParent( HashSet<string> paths ) {
            var result = new Dictionary<string, List<string>>( );

            foreach ( var path in paths ) {
                var dotIndex = path.IndexOf( '.' );
                string topParent;
                string childPath;

                if ( dotIndex > 0 ) {
                    topParent = path.Substring( 0, dotIndex );
                    childPath = path;
                } else {
                    // ドットがない場合はそのパス自体がトップレベル
                    topParent = path;
                    childPath = path;
                }

                if ( !result.TryGetValue( topParent, out var list ) ) {
                    list = new List<string>( );
                    result.Add( topParent, list );
                }
                list.Add( childPath );
            }

            return result;
        }

        string GetParentPropertyPath( string path, string[] childSuffixes ) {
            foreach ( var suffix in childSuffixes ) {
                // 配列アクセスの場合は特別処理（.Array.data[で始まる部分を探す）
                if ( suffix == ".Array.data[" ) {
                    var idx = path.LastIndexOf( suffix );
                    if ( idx > 0 ) {
                        return path.Substring( 0, idx );
                    }
                }
                // その他のサフィックスはパスの末尾にマッチする場合のみ
                else if ( path.EndsWith( suffix ) ) {
                    return path.Substring( 0, path.Length - suffix.Length );
                }
            }
            return null;
        }

        bool IsChildOfExisting( string path, HashSet<string> existingPaths, string[] childSuffixes ) {
            foreach ( var existing in existingPaths ) {
                foreach ( var suffix in childSuffixes ) {
                    // 配列アクセスの場合
                    if ( suffix == ".Array.data[" ) {
                        if ( path.StartsWith( existing + suffix ) ) {
                            return true;
                        }
                    }
                    // その他のサフィックス：完全一致のみ
                    else if ( path == existing + suffix ) {
                        return true;
                    }
                }
            }
            return false;
        }

        string GetPropertyDisplayName( string propertyPath, Object instanceObject ) {
            var match = PrefabWindowUtility.BlendShapeRegex.Match( propertyPath );
            if ( match.Success && instanceObject is SkinnedMeshRenderer smr ) {
                var idx = int.Parse( match.Groups[1].Value );
                if ( smr.sharedMesh != null && idx < smr.sharedMesh.blendShapeCount ) {
                    return $"BlendShape[{idx}]: {smr.sharedMesh.GetBlendShapeName( idx )}";
                }
            }
            // プロパティパスを短縮表示
            var lastDot = propertyPath.LastIndexOf( '.' );
            return lastDot >= 0 ? propertyPath.Substring( lastDot + 1 ) : propertyPath;
        }

        // Foldout状態同期用キャッシュ（タプルキーで文字列生成を回避）
        Dictionary<(int, string), bool> foldoutStateCache = new Dictionary<(int, string), bool>();

        bool CheckAllPropertiesSame( SerializedObject instanceSO, SerializedObject originalSO, List<PropertyModification> mods ) {
            if ( mods == null || mods.Count == 0 ) return true;

            foreach ( var mod in mods ) {
                var instanceProp = GetCachedProperty( instanceSO, mod.propertyPath );
                var originalProp = GetCachedProperty( originalSO, mod.propertyPath );

                if ( instanceProp == null || originalProp == null ) continue;
                if ( !SerializedProperty.DataEquals( instanceProp, originalProp ) ) {
                    return false;
                }
            }
            return true;
        }

        void DrawInlinePropertyItem( ObjectOverride item, Object original, string propertyPath, string displayName, List<PropertyModification> relatedMods, bool isSameValue ) {
            var instanceSO = GetCachedSerializedObject( item.instanceObject );
            var originalSO = GetCachedSerializedObject( original );
            var instanceProp = GetCachedProperty( instanceSO, propertyPath );
            var originalProp = GetCachedProperty( originalSO, propertyPath );

            if ( instanceProp == null ) return;

            // Foldout状態をキャッシュから復元・同期
            var cacheKey = ( item.instanceObject.GetInstanceID( ), propertyPath );
            if ( foldoutStateCache.TryGetValue( cacheKey, out var cachedState ) ) {
                instanceProp.isExpanded = cachedState;
                if ( originalProp != null ) originalProp.isExpanded = cachedState;
            }

            bool prevInstanceExpanded = instanceProp.isExpanded;
            bool prevOriginalExpanded = originalProp?.isExpanded ?? false;

            // 同値の場合はDisabled表示（同値判定は事前計算済み）
            if ( isSameValue ) {
                EditorGUI.BeginDisabledGroup( true );
            }

            using ( new EditorGUILayout.HorizontalScope( ) ) {
                // プロパティ名
                EditorGUILayout.LabelField( displayName, GUILayout.Width( 150 ) );

                // 旧値（PropertyField - 変更は反映しない）
                var propFieldStopwatch = enableProfiling ? System.Diagnostics.Stopwatch.StartNew( ) : null;
                if ( originalProp != null ) {
                    EditorGUI.BeginChangeCheck( );
                    if ( enableProfiling ) propertyFieldCount++;
                    EditorGUILayout.PropertyField( originalProp, GUIContent.none, true );
                    if ( EditorGUI.EndChangeCheck( ) ) {
                        // 変更を破棄（Updateで元に戻る）
                        originalSO.Update( );
                    }
                } else {
                    EditorGUILayout.LabelField( "null" );
                }

                // 矢印
                EditorGUILayout.LabelField( "→", GUILayout.Width( 20 ) );

                // 新値（PropertyField - 変更は反映しない）
                EditorGUI.BeginChangeCheck( );
                if ( enableProfiling ) propertyFieldCount++;
                EditorGUILayout.PropertyField( instanceProp, GUIContent.none, true );
                if ( EditorGUI.EndChangeCheck( ) ) {
                    // 変更を破棄（Updateで元に戻る）
                    instanceSO.Update( );
                }
                if ( propFieldStopwatch != null ) {
                    lastPropertyFieldTime += propFieldStopwatch.Elapsed.TotalMilliseconds;
                }

                // Apply/Revertボタン
                if ( GUILayout.Button( "A", GUILayout.Width( SMALL_BUTTON_WIDTH ) ) ) {
                    ApplyButton( instanceProp, prefabFilePath );
                }
                if ( GUILayout.Button( "R", GUILayout.Width( SMALL_BUTTON_WIDTH ) ) ) {
                    RevertButton( instanceProp );
                }
            }

            if ( isSameValue ) {
                EditorGUI.EndDisabledGroup( );
            }

            // Foldout状態の変更を検出して同期・キャッシュ
            bool newState = instanceProp.isExpanded;
            if ( originalProp != null && originalProp.isExpanded != prevOriginalExpanded ) {
                newState = originalProp.isExpanded;
            } else if ( instanceProp.isExpanded != prevInstanceExpanded ) {
                newState = instanceProp.isExpanded;
            }

            if ( newState != prevInstanceExpanded || newState != prevOriginalExpanded ) {
                instanceProp.isExpanded = newState;
                if ( originalProp != null ) originalProp.isExpanded = newState;
                foldoutStateCache[cacheKey] = newState;
            }
        }

        void DrawListItemBase( Object obj, bool isSelected, System.Action onSelect, System.Action onApply, System.Action onRevert ) {
            // GUI直接描画でパフォーマンス向上
            var rect = GUILayoutUtility.GetRect( 0, LIST_ITEM_HEIGHT + 4, GUILayout.ExpandWidth( true ) );
            var indentOffset = EditorGUI.indentLevel * 15f;
            rect.x += indentOffset;
            rect.width -= indentOffset;

            // 背景
            if ( isSelected ) {
                EditorGUI.DrawRect( rect, SELECTED_ITEM_BG_COLOR );
            }
            GUI.Box( rect, GUIContent.none, EditorStyles.helpBox );

            // 内部の余白
            var innerRect = new Rect( rect.x + 4, rect.y + 2, rect.width - 8, LIST_ITEM_HEIGHT );

            // アイコン
            var iconRect = new Rect( innerRect.x, innerRect.y, ICON_SIZE, ICON_SIZE );
            var icon = GetMiniThumbnailProfiled( obj );
            if ( icon != null ) {
                GUI.DrawTexture( iconRect, icon, ScaleMode.ScaleToFit );
            }

            // ボタン（右端から配置）
            var buttonR = new Rect( innerRect.xMax - SMALL_BUTTON_WIDTH, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT );
            var buttonA = new Rect( buttonR.x - SMALL_BUTTON_WIDTH - 2, innerRect.y, SMALL_BUTTON_WIDTH, LIST_ITEM_HEIGHT );

            // ラベル（選択可能な場合はボタン、そうでなければラベル）
            var labelRect = new Rect( iconRect.xMax + 4, innerRect.y, buttonA.x - iconRect.xMax - 8, LIST_ITEM_HEIGHT );
            if ( onSelect != null ) {
                if ( GUI.Button( labelRect, obj.name, EditorStyles.label ) ) {
                    onSelect.Invoke( );
                }
            } else {
                GUI.Label( labelRect, obj.name );
            }

            // Applyボタン
            if ( GUI.Button( buttonA, "A" ) ) {
                onApply?.Invoke( );
            }
            // Revertボタン
            if ( GUI.Button( buttonR, "R" ) ) {
                onRevert?.Invoke( );
            }
        }

        void DrawLogSectionCompact( ) {
            using ( new EditorGUILayout.VerticalScope( EditorStyles.helpBox, GUILayout.MaxHeight( 80 ) ) ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    EditorGUILayout.LabelField( $"Log ({log.Count})", EditorStyles.boldLabel );
                    if ( log.Count > 0 && GUILayout.Button( "Clear", EditorStyles.miniButton, GUILayout.Width( 50 ) ) ) {
                        log.Clear( );
                    }
                }
                scroll_log = EditorGUILayout.BeginScrollView( scroll_log, GUILayout.MaxHeight( 60 ) );
                foreach ( var item in log ) {
                    EditorGUILayout.LabelField( item, EditorStyles.miniLabel );
                }
                EditorGUILayout.EndScrollView( );
            }
        }
        #endregion

        private void OnGUI( ) {
            if ( EditorApplication.isPlaying ) {
                EditorGUILayout.HelpBox( "Playモード中は使用できません。\nCannot be used during Play mode.", MessageType.Warning );
                return;
            }

            // 初期状態のチェック
            if ( selectedObj == null || EditorUtility.IsPersistent( selectedObj ) ) {
                if ( GUILayout.Button( "Refresh", GUILayout.Width( BUTTON_WIDTH_MEDIUM ) ) ) {
                    UpdateModifiedList( );
                }
                EditorGUILayout.HelpBox( "シーン上にあるGameObjectを選択してください。\nSelect a GameObject on the scene.", MessageType.Warning );
                return;
            }
            if ( rootObj == null ) {
                if ( GUILayout.Button( "Refresh", GUILayout.Width( BUTTON_WIDTH_MEDIUM ) ) ) {
                    UpdateModifiedList( );
                }
                EditorGUILayout.HelpBox( "prefabに属しているオブジェクトを選択してください。\nSelect the objects belonging to the prefab.", MessageType.Warning );
                return;
            }

            // プロファイリングバーの高さ
            const float PROFILING_BAR_HEIGHT = 20f;

            // 計測開始
            if ( enableProfiling ) {
                onGuiCallCount++;
                getThumbnailCallCount = 0;
                // 累積計測値をリセット
                lastDrawOverrideItemTime = 0;
                drawOverrideItemCount = 0;
                lastDrawInlinePropertyListTime = 0;
                drawInlinePropertyListCount = 0;
                lastPropertyFieldTime = 0;
                propertyFieldCount = 0;
                lastGroupedDataTime = 0;
                groupedDataCacheHit = 0;
                groupedDataCacheMiss = 0;
                profilingStopwatch.Restart( );
            }

            // ヘッダー（上部固定）
            DrawHeader( );
            PrefabWindowUtility.DrawSeparator( 2 );

            if ( enableProfiling ) {
                lastHeaderTime = profilingStopwatch.Elapsed.TotalMilliseconds;
                profilingStopwatch.Restart( );
            }

            // パネル高さ計算（プロファイリングバー分を常に確保）
            float panelHeight = position.height - 90 - PROFILING_BAR_HEIGHT;
            if ( panelHeight < 100 ) panelHeight = 100;

            // 単一パネルレイアウト（インライン展開式）
            DrawMainPanel( panelHeight );

            if ( enableProfiling ) {
                lastLeftPanelTime = profilingStopwatch.Elapsed.TotalMilliseconds;
                lastRightPanelTime = 0;
                lastTotalTime = lastHeaderTime + lastLeftPanelTime;
                CheckAutoLog( );
            }

            // プロファイリング結果表示（常に最下部）
            GUILayout.FlexibleSpace( );
            DrawProfilingInfo( );
        }

        void DrawProfilingInfo( ) {
            using ( new EditorGUILayout.HorizontalScope( EditorStyles.toolbar ) ) {
                EditorGUI.BeginChangeCheck( );
                enableProfiling = GUILayout.Toggle( enableProfiling, "Profile", EditorStyles.toolbarButton, GUILayout.Width( 55 ) );
                if ( EditorGUI.EndChangeCheck( ) ) {
                    if ( enableProfiling ) {
                        onGuiCallCount = 0;
                        Debug.Log( "[ApplyPrefabWindow] Profiling enabled - scroll or interact to see metrics" );
                    }
                }
                if ( enableProfiling ) {
                    GUILayout.Label( $"OnGUI:{onGuiCallCount} Total:{lastTotalTime:F2}ms", EditorStyles.miniLabel );
                    if ( GUILayout.Button( "Log", EditorStyles.toolbarButton, GUILayout.Width( 35 ) ) ) {
                        LogDetailedProfiling( );
                    }
                    if ( GUILayout.Button( "Auto", EditorStyles.toolbarButton, GUILayout.Width( 40 ) ) ) {
                        // 1秒間の自動ログ
                        StartAutoLog( );
                    }
                }
                GUILayout.FlexibleSpace( );
            }
        }

        private bool autoLogEnabled = false;
        private float autoLogStartTime;
        private int autoLogStartCallCount;

        void StartAutoLog( ) {
            autoLogEnabled = true;
            autoLogStartTime = Time.realtimeSinceStartup;
            autoLogStartCallCount = onGuiCallCount;
            getThumbnailCallCount = 0;
            serializedObjectCallCount = 0;
            Debug.Log( "[ApplyPrefabWindow] Auto profiling started - scroll now! (1 second)" );
        }

        void CheckAutoLog( ) {
            if ( !autoLogEnabled ) return;
            if ( Time.realtimeSinceStartup - autoLogStartTime > 1f ) {
                autoLogEnabled = false;
                int callsInSecond = onGuiCallCount - autoLogStartCallCount;
                Debug.Log( $"[ApplyPrefabWindow Auto Profile Result]\n" +
                    $"  OnGUI calls/sec: {callsInSecond}\n" +
                    $"  Total items: {totalItemCount}\n" +
                    $"  Avg OnGUI time: {lastTotalTime:F2}ms\n" +
                    $"  DrawChangesList: {lastDrawChangesListTime:F2}ms\n" +
                    $"    - ObjOverrides: {lastObjOverridesTime:F2}ms\n" +
                    $"    - CompOverrides: {lastCompOverridesTime:F2}ms\n" +
                    $"  DrawOverrideItem: {lastDrawOverrideItemTime:F2}ms ({drawOverrideItemCount} items)\n" +
                    $"    - InlinePropertyList: {lastDrawInlinePropertyListTime:F2}ms ({drawInlinePropertyListCount} lists)\n" +
                    $"    - PropertyField: {lastPropertyFieldTime:F2}ms ({propertyFieldCount} fields)\n" +
                    $"  GroupedData: {lastGroupedDataTime:F2}ms (hit:{groupedDataCacheHit} miss:{groupedDataCacheMiss})" );
            }
        }

        void LogDetailedProfiling( ) {
            Debug.Log( $"[ApplyPrefabWindow Profiling]\n" +
                $"  OnGUI call count: {onGuiCallCount}\n" +
                $"  Header: {lastHeaderTime:F2}ms\n" +
                $"  Total: {lastTotalTime:F2}ms\n" +
                $"  DrawChangesList: {lastDrawChangesListTime:F2}ms\n" +
                $"    - ObjOverrides: {lastObjOverridesTime:F2}ms\n" +
                $"    - CompOverrides: {lastCompOverridesTime:F2}ms\n" +
                $"  DrawOverrideItem: {lastDrawOverrideItemTime:F2}ms ({drawOverrideItemCount} items)\n" +
                $"    - InlinePropertyList: {lastDrawInlinePropertyListTime:F2}ms ({drawInlinePropertyListCount} lists)\n" +
                $"    - PropertyField: {lastPropertyFieldTime:F2}ms ({propertyFieldCount} fields)\n" +
                $"  GroupedData: {lastGroupedDataTime:F2}ms (hit:{groupedDataCacheHit} miss:{groupedDataCacheMiss})" );
        }

        Texture GetMiniThumbnailProfiled( Object obj ) {
            if ( obj == null ) return null;
            if ( enableProfiling ) {
                getThumbnailCallCount++;
            }
            if ( iconCache.TryGetValue( obj, out var cached ) ) {
                return cached;
            }
            var icon = AssetPreview.GetMiniThumbnail( obj );
            iconCache[obj] = icon;
            return icon;
        }
        #endregion
    }
}
#endif