#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using System.Linq;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public class ApplyPrefabWindow : EditorWindow {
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

        // 左右分割レイアウト定数
        private const float LEFT_PANEL_MIN_WIDTH = 200f;
        private const float LEFT_PANEL_DEFAULT_WIDTH = 300f;
        private const float LEFT_PANEL_MAX_WIDTH = 500f;
        private const float DIVIDER_WIDTH = 4f;
        private const float HEADER_HEIGHT = 60f;
        private const string PREF_LEFT_PANEL_WIDTH = "ApplyPrefabWindow_LeftPanelWidth";

        // メッセージ定数
        private const string MSG_CANNOT_APPLY_NOT_SAVED = "prefabファイルとして保存されていないオブジェクトはApplyできません。";

        Vector2 scroll;
        Vector2 scrollLeft;
        Vector2 scrollRight;
        Vector2 scroll_log;
        float leftPanelWidth;
        bool isDraggingDivider;
        List<string> log = new List<string>();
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

        Object selectedComponent;
        Object selectedObjectOverride;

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
            leftPanelWidth = EditorPrefs.GetFloat( PREF_LEFT_PANEL_WIDTH, LEFT_PANEL_DEFAULT_WIDTH );
        }

        void OnDisable( ) {
            EditorPrefs.SetFloat( PREF_LEFT_PANEL_WIDTH, leftPanelWidth );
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
            selectedComponent = null;
            propertyModifications.Clear( );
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
            propertyModifications.Clear( );
            foreach ( var item in modifications ) {
                if ( item.target == null ) {
                    continue;
                }
                List<PropertyModification> list;
                if ( !propertyModifications.TryGetValue( item.target, out list ) ) {
                    list = new List<PropertyModification>( );
                    propertyModifications.Add( item.target, list );
                }
                list.Add( item );
            }

            firstComponents.Clear( );
            foreach ( var item in modifiedComponents ) {
                if ( !firstComponents.Any( v => v.GetType( ) == item.GetType( ) ) ) {
                    firstComponents.Add( item );
                }
            }
            firstComponents.Sort( ( a, b ) => Comparer<string>.Default.Compare( a.GetType( ).Name, b.GetType( ).Name ) );
        }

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
            List<PropertyModification> list;
            var original = componentOverride.GetAssetObject( );
            if ( !propertyModifications.TryGetValue( original, out list ) ) {
                return null;
            }
            List<SerializedProperty> sameValues = new List<SerializedProperty>( );
            var instanceSerializedObject = new SerializedObject(  componentOverride.instanceObject );
            var assetSerializedObject = new SerializedObject(  original );
            foreach ( var item in list ) {
                var instanceProp = instanceSerializedObject.FindProperty( item.propertyPath );
                var assetProp = assetSerializedObject.FindProperty( item.propertyPath );
                if ( instanceProp == null || assetProp == null ) {
                    continue;
                }
                if ( SerializedProperty.DataEquals( instanceProp, assetProp ) ) {
                    sameValues.Add( instanceProp );
                }
            }
            return sameValues;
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
        void DrawPrefabInfo( ) {
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                EditorGUILayout.PrefixLabel( "Root" );
                var icon = AssetPreview.GetMiniThumbnail( rootObj );
                var rect = EditorGUILayout.GetControlRect( );
                if ( GUI.Button( rect, new GUIContent( rootObj.name, icon ), EditorStyles.objectField ) ) {
                    EditorGUIUtility.PingObject( rootObj );
                    Selection.activeObject = rootObj;
                }
            }
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                EditorGUILayout.PrefixLabel( "Prefab" );
                if ( GUILayout.Button( prefabFilePath, EditorStyles.objectField ) ) {
                    EditorGUIUtility.PingObject( prefabFileAsset );
                }
            }
            EditorGUILayout.LabelField( "Prefab Type", prefabTypeStr );

            // Prefab Variant階層表示（2層以上の場合のみ表示）
            if ( prefabHierarchy.Count > 1 ) {
                foldoutPrefabHierarchy = EditorGUILayout.Foldout( foldoutPrefabHierarchy, $"Prefab Hierarchy ({prefabHierarchy.Count} layers)", true );
                if ( foldoutPrefabHierarchy ) {
                    EditorGUI.indentLevel++;
                    for ( int i = 0; i < prefabHierarchy.Count; i++ ) {
                        var layer = prefabHierarchy[i];
                        var isCurrentPrefab = ( i == prefabHierarchy.Count - 1 );
                        var typeLabel = PrefabWindowUtility.GetPrefabTypeShortName( layer.type );
                        var prefix = isCurrentPrefab ? "  └ " : "  │ ";
                        if ( i == 0 ) {
                            prefix = "  ";
                        }

                        using ( new EditorGUILayout.HorizontalScope( ) ) {
                            var icon = AssetPreview.GetMiniThumbnail( layer.prefabAsset );
                            var displayName = $"{prefix}[{typeLabel}] {layer.prefabAsset.name}";
                            var style = isCurrentPrefab ? EditorStyles.boldLabel : EditorStyles.label;
                            var rect = EditorGUILayout.GetControlRect( );
                            if ( GUI.Button( rect, new GUIContent( displayName, icon, layer.path ), style ) ) {
                                EditorGUIUtility.PingObject( layer.prefabAsset );
                            }
                        }
                    }
                    EditorGUI.indentLevel--;
                }
            }

            PrefabWindowUtility.DrawSeparator( );
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                EditorGUILayout.PrefixLabel( "Selected" );
                var icon = AssetPreview.GetMiniThumbnail( selectedObj );
                var rect = EditorGUILayout.GetControlRect( );
                if ( GUI.Button( rect, new GUIContent( selectedObj.name, icon ), EditorStyles.objectField ) ) {
                    EditorGUIUtility.PingObject( selectedObj );
                }
            }
            if ( !isOverwritable ) {
                EditorGUILayout.HelpBox( MSG_CANNOT_APPLY_NOT_SAVED, MessageType.Warning );
            }
        }

        void DrawFilterToggles( ) {
            EditorGUI.BeginChangeCheck( );
            addGameObjects = EditorGUILayout.Toggle( "Add GameObjects", addGameObjects );
            addComponents = EditorGUILayout.Toggle( "Add Components", addComponents );
#if UNITY_2022_1_OR_NEWER
            removeGameObjects = EditorGUILayout.Toggle( "Remove GameObjects", removeGameObjects );
#endif
            removeComponents = EditorGUILayout.Toggle( "Remove Components", removeComponents );
            objectOverrides = EditorGUILayout.Toggle( "Object Overrides", objectOverrides );
            componentOverrides = EditorGUILayout.Toggle( "Component Overrides", componentOverrides );
            if ( EditorGUI.EndChangeCheck( ) ) {
                UpdateModifiedList( );
            }
        }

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
                    }
                }
            }
            foreach ( var item in firstComponents ) {
                var rect = EditorGUILayout.GetControlRect();
                var width = rect.width;

                var icon = AssetPreview.GetMiniThumbnail(item);
                rect.width = 15;
                if ( icon != null ) {
                    GUI.DrawTexture( rect, icon );
                }

                rect.x += rect.width;
                rect.width = width - rect.width;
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
                }
            }
        }

        void DrawActionButtons( ) {
            PrefabWindowUtility.DrawSeparator( );
            if ( !isOverwritable ) {
                EditorGUILayout.HelpBox( MSG_CANNOT_APPLY_NOT_SAVED, MessageType.Warning );
            }
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                if ( GUILayout.Button( "Apply Children", GUILayout.Height( BUTTON_HEIGHT_LARGE ) ) && EditorUtility.DisplayDialog( "Apply", "子オブジェクトをPrefabに Apply してもよろしいですか？\n\nAre you sure you want to APPLY children objects to Prefab?", "Apply", "No" ) ) {
                    log.Clear( );
                    ModifyPrefab( ModifyMode.Apply );
                }
            }
            GUI.backgroundColor = tempColor;
            if ( GUILayout.Button( "Revert Children", GUILayout.Height( BUTTON_HEIGHT_LARGE ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトをRevertしてもよろしいですか？\n\nAre you sure you want to Revert children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab( ModifyMode.Revert );
            }
            if ( GUILayout.Button( "Revert Same Value Children", GUILayout.Height( BUTTON_HEIGHT_LARGE ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトの同じ値をRevertしてもよろしいですか？\n\nAre you sure you want to Revert Same Value children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab( ModifyMode.RevertSameValue );
            }
        }

        void DrawLogSection( ) {
            scroll_log = EditorGUILayout.BeginScrollView( scroll_log, GUILayout.MaxHeight( LOG_SCROLL_MAX_HEIGHT ) );
            foreach ( var item in log ) {
                EditorGUILayout.LabelField( item );
            }
            EditorGUILayout.EndScrollView( );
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
                var rootIcon = AssetPreview.GetMiniThumbnail( rootObj );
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

        void DrawLeftPanel( float height ) {
            using ( var scope = new EditorGUILayout.VerticalScope( GUILayout.Width( leftPanelWidth ), GUILayout.Height( height ) ) ) {
                scrollLeft = EditorGUILayout.BeginScrollView( scrollLeft );

                // フィルター（コンパクト表示）
                DrawFilterTogglesCompact( );
                PrefabWindowUtility.DrawSeparator( );

                // コンポーネントフィルター
                DrawComponentFilter( );
                PrefabWindowUtility.DrawSeparator( );

                // 確認オプション
                DrawConfirmOptions( );
                PrefabWindowUtility.DrawSeparator( );

                // 変更一覧
                DrawChangesList( );

                EditorGUILayout.EndScrollView( );

                // アクションボタン（下部固定）
                DrawActionButtonsCompact( );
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
            int totalCount = 0;
            if ( addGameObjects ) totalCount += addedObjectsList.Count( );
            if ( addComponents ) totalCount += addedComponentsList.Where( v => !ignoreComponents.Contains( v.instanceComponent.GetType( ).Name ) ).Count( );
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects ) totalCount += removedObjectsList.Count( );
#endif
            if ( removeComponents ) totalCount += removedComponentsList.Where( v => !ignoreComponents.Contains( v.assetComponent.GetType( ).Name ) ).Count( );
            if ( objectOverrides ) totalCount += objectsOverridesList.Count( );
            if ( componentOverrides ) totalCount += componentsOverridesList.Where( v => !ignoreComponents.Contains( v.instanceObject.GetType( ).Name ) ).Count( );

            EditorGUILayout.LabelField( $"Changes ({totalCount})", EditorStyles.boldLabel );

            // Added GameObjects
            if ( addGameObjects && addedObjectsList.Any( ) ) {
                var addedList = addedObjectsList.ToList( );
                foldoutAddedGameObjects = EditorGUILayout.Foldout( foldoutAddedGameObjects, $"Added GameObjects ({addedList.Count})", true );
                if ( foldoutAddedGameObjects ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in addedList ) {
                        DrawChangeListItem( item.instanceGameObject, item.instanceGameObject, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Added Components
            if ( addComponents && addedComponentsList.Any( ) ) {
                var filteredList = addedComponentsList.Where( v => !ignoreComponents.Contains( v.instanceComponent.GetType( ).Name ) ).ToList( );
                if ( filteredList.Any( ) ) {
                    foldoutAddedComponents = EditorGUILayout.Foldout( foldoutAddedComponents, $"Added Components ({filteredList.Count})", true );
                    if ( foldoutAddedComponents ) {
                        EditorGUI.indentLevel++;
                        foreach ( var item in filteredList ) {
                            DrawChangeListItem( item.instanceComponent, item.instanceComponent, item );
                        }
                        EditorGUI.indentLevel--;
                    }
                }
            }

#if UNITY_2022_1_OR_NEWER
            // Removed GameObjects
            if ( removeGameObjects && removedObjectsList.Any( ) ) {
                var removedObjList = removedObjectsList.ToList( );
                foldoutRemovedGameObjects = EditorGUILayout.Foldout( foldoutRemovedGameObjects, $"Removed GameObjects ({removedObjList.Count})", true );
                if ( foldoutRemovedGameObjects ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in removedObjList ) {
                        DrawChangeListItem( item.assetGameObject, item.assetGameObject, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }
#endif

            // Removed Components
            if ( removeComponents && removedComponentsList.Any( ) ) {
                var filteredRemovedList = removedComponentsList.Where( v => !ignoreComponents.Contains( v.assetComponent.GetType( ).Name ) ).ToList( );
                if ( filteredRemovedList.Any( ) ) {
                    foldoutRemovedComponents = EditorGUILayout.Foldout( foldoutRemovedComponents, $"Removed Components ({filteredRemovedList.Count})", true );
                    if ( foldoutRemovedComponents ) {
                        EditorGUI.indentLevel++;
                        foreach ( var item in filteredRemovedList ) {
                            DrawChangeListItem( item.assetComponent, item.assetComponent, item );
                        }
                        EditorGUI.indentLevel--;
                    }
                }
            }

            // Object Overrides
            if ( objectOverrides && objectsOverridesList.Any( ) ) {
                var objOverridesList = objectsOverridesList.ToList( );
                foldoutObjectOverrides = EditorGUILayout.Foldout( foldoutObjectOverrides, $"Object Overrides ({objOverridesList.Count})", true );
                if ( foldoutObjectOverrides ) {
                    EditorGUI.indentLevel++;
                    foreach ( var item in objOverridesList ) {
                        bool isSelected = selectedObjectOverride == item.instanceObject;
                        DrawOverrideListItem( item.instanceObject, isSelected, ( ) => {
                            selectedObjectOverride = isSelected ? null : item.instanceObject;
                            selectedComponent = null;
                        }, item );
                    }
                    EditorGUI.indentLevel--;
                }
            }

            // Component Overrides
            if ( componentOverrides && componentsOverridesList.Any( ) ) {
                var filteredCompOverridesList = componentsOverridesList.Where( v => !ignoreComponents.Contains( v.instanceObject.GetType( ).Name ) ).ToList( );
                if ( filteredCompOverridesList.Any( ) ) {
                    foldoutComponentOverrides = EditorGUILayout.Foldout( foldoutComponentOverrides, $"Component Overrides ({filteredCompOverridesList.Count})", true );
                    if ( foldoutComponentOverrides ) {
                        EditorGUI.indentLevel++;
                        foreach ( var item in filteredCompOverridesList ) {
                            bool isSelected = selectedComponent == item.instanceObject;
                            DrawOverrideListItem( item.instanceObject, isSelected, ( ) => {
                                selectedComponent = isSelected ? null : item.instanceObject;
                                selectedObjectOverride = null;
                            }, item );
                        }
                        EditorGUI.indentLevel--;
                    }
                }
            }
        }

        void DrawChangeListItem( Object displayObj, Object targetObj, PrefabOverride overrideItem ) {
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                var icon = AssetPreview.GetMiniThumbnail( displayObj );
                var content = new GUIContent( displayObj.name, icon );
                EditorGUILayout.LabelField( content );
                if ( GUILayout.Button( "A", GUILayout.Width( 20 ) ) ) {
                    if ( !confirmWhenApply || EditorUtility.DisplayDialog( "Apply", $"Apply?\n\n{targetObj}", "Apply", "No" ) ) {
                        overrideItem.Apply( );
                        UpdateModifiedList( );
                    }
                }
                if ( GUILayout.Button( "R", GUILayout.Width( 20 ) ) ) {
                    if ( !confirmWhenRevert || EditorUtility.DisplayDialog( "Revert", $"Revert?\n\n{targetObj}", "Yes", "No" ) ) {
                        overrideItem.Revert( );
                        UpdateModifiedList( );
                    }
                }
            }
        }

        void DrawOverrideListItem( Object obj, bool isSelected, System.Action onSelect, PrefabOverride overrideItem ) {
            var bgColor = GUI.backgroundColor;
            if ( isSelected ) {
                GUI.backgroundColor = SELECTED_ITEM_BG_COLOR;
            }
            using ( new EditorGUILayout.HorizontalScope( EditorStyles.helpBox ) ) {
                GUI.backgroundColor = bgColor;
                var icon = AssetPreview.GetMiniThumbnail( obj );
                var content = new GUIContent( obj.name, icon );
                if ( GUILayout.Button( content, EditorStyles.label ) ) {
                    onSelect?.Invoke( );
                }
                if ( GUILayout.Button( "A", GUILayout.Width( 20 ) ) ) {
                    ApplyButton( obj, overrideItem );
                }
                if ( GUILayout.Button( "R", GUILayout.Width( 20 ) ) ) {
                    RevertButton( obj, overrideItem );
                }
            }
        }

        void DrawActionButtonsCompact( ) {
            PrefabWindowUtility.DrawSeparator( );
            if ( !isOverwritable ) {
                EditorGUILayout.HelpBox( MSG_CANNOT_APPLY_NOT_SAVED, MessageType.Warning );
            }

            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = APPLY_BUTTON_COLOR;
            using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                if ( GUILayout.Button( "Apply All", GUILayout.Height( 30 ) ) && EditorUtility.DisplayDialog( "Apply", "Apply children to Prefab?", "Apply", "No" ) ) {
                    log.Clear( );
                    ModifyPrefab( ModifyMode.Apply );
                }
            }
            GUI.backgroundColor = tempColor;

            using ( new EditorGUILayout.HorizontalScope( ) ) {
                if ( GUILayout.Button( "Revert All", GUILayout.Height( 25 ) ) && EditorUtility.DisplayDialog( "Revert", "Revert children?", "Yes", "No" ) ) {
                    log.Clear( );
                    ModifyPrefab( ModifyMode.Revert );
                }
                if ( GUILayout.Button( "Revert Same", GUILayout.Height( 25 ) ) && EditorUtility.DisplayDialog( "Revert Same Value", "Revert same value children?", "Yes", "No" ) ) {
                    log.Clear( );
                    ModifyPrefab( ModifyMode.RevertSameValue );
                }
            }
        }

        void DrawDivider( Rect panelRect ) {
            var dividerRect = new Rect( leftPanelWidth, panelRect.y, DIVIDER_WIDTH, panelRect.height );
            EditorGUIUtility.AddCursorRect( dividerRect, MouseCursor.ResizeHorizontal );

            // 分割バー描画
            var dividerColor = new Color( 0.3f, 0.3f, 0.3f );
            EditorGUI.DrawRect( dividerRect, dividerColor );

            // ドラッグ処理
            var e = Event.current;
            if ( e.type == EventType.MouseDown && dividerRect.Contains( e.mousePosition ) ) {
                isDraggingDivider = true;
                e.Use( );
            }
            if ( isDraggingDivider ) {
                if ( e.type == EventType.MouseDrag ) {
                    leftPanelWidth = Mathf.Clamp( e.mousePosition.x, LEFT_PANEL_MIN_WIDTH, Mathf.Min( LEFT_PANEL_MAX_WIDTH, position.width - 200 ) );
                    Repaint( );
                    e.Use( );
                }
                if ( e.type == EventType.MouseUp ) {
                    isDraggingDivider = false;
                    e.Use( );
                }
            }
        }

        void DrawRightPanel( float height ) {
            float rightPanelWidth = position.width - leftPanelWidth - DIVIDER_WIDTH;
            using ( new EditorGUILayout.VerticalScope( GUILayout.Width( rightPanelWidth ), GUILayout.Height( height ) ) ) {
                // 選択中のOverride詳細を表示
                Object selectedOverride = selectedObjectOverride ?? selectedComponent;

                if ( selectedOverride == null ) {
                    EditorGUILayout.HelpBox( "左側のリストからOverride項目を選択してください。\nSelect an override item from the list.", MessageType.Info );
                } else {
                    DrawOverrideDetails( selectedOverride );
                }

                // ログセクション
                GUILayout.FlexibleSpace( );
                DrawLogSectionCompact( );
            }
        }

        void DrawOverrideDetails( Object selectedOverride ) {
            // ヘッダー
            using ( new EditorGUILayout.HorizontalScope( EditorStyles.toolbar ) ) {
                var icon = AssetPreview.GetMiniThumbnail( selectedOverride );
                EditorGUILayout.LabelField( new GUIContent( selectedOverride.name, icon ), EditorStyles.boldLabel );
                if ( GUILayout.Button( "Select", EditorStyles.toolbarButton, GUILayout.Width( 60 ) ) ) {
                    Selection.activeObject = selectedOverride;
                    EditorGUIUtility.PingObject( selectedOverride );
                }
            }

            // パス表示
            if ( selectedOverride is Component comp ) {
                EditorGUILayout.LabelField( $"Path: {GetGameObjectPath( comp.gameObject )}", EditorStyles.miniLabel );
            } else if ( selectedOverride is GameObject go ) {
                EditorGUILayout.LabelField( $"Path: {GetGameObjectPath( go )}", EditorStyles.miniLabel );
            }

            PrefabWindowUtility.DrawSeparator( );

            // プロパティ一覧
            scrollRight = EditorGUILayout.BeginScrollView( scrollRight );

            ObjectOverride targetOverride = null;
            if ( selectedObjectOverride != null ) {
                targetOverride = objectsOverridesList.FirstOrDefault( v => v.instanceObject == selectedObjectOverride );
            } else if ( selectedComponent != null ) {
                targetOverride = componentsOverridesList.FirstOrDefault( v => v.instanceObject == selectedComponent );
            }

            if ( targetOverride != null ) {
                // Apply All / Revert All ボタン
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    var tempColor = GUI.backgroundColor;
                    GUI.backgroundColor = APPLY_BUTTON_COLOR;
                    using ( new EditorGUI.DisabledGroupScope( !isOverwritable ) ) {
                        if ( GUILayout.Button( "Apply All", GUILayout.Width( 80 ) ) ) {
                            ApplyButton( targetOverride.instanceObject, targetOverride );
                        }
                    }
                    GUI.backgroundColor = tempColor;
                    if ( GUILayout.Button( "Revert All", GUILayout.Width( 80 ) ) ) {
                        RevertButton( targetOverride.instanceObject, targetOverride );
                    }
                    RevertSameValueButton( targetOverride );
                }

                PrefabWindowUtility.DrawSeparator( );

                // プロパティ一覧
                var original = targetOverride.GetAssetObject( );
                List<PropertyModification> list;
                if ( propertyModifications.TryGetValue( original, out list ) ) {
                    foreach ( var modify in list ) {
                        var originalSerializedObject = new SerializedObject( original );
                        var originalProp = originalSerializedObject.FindProperty( modify.propertyPath );
                        var itemSerializedObject = new SerializedObject( targetOverride.instanceObject );
                        var itemProp = itemSerializedObject.FindProperty( modify.propertyPath );

                        using ( new EditorGUILayout.VerticalScope( EditorStyles.helpBox ) ) {
                            EditorGUILayout.LabelField( PrefabWindowUtility.GetPropertyLabel( modify.propertyPath, targetOverride.instanceObject ), EditorStyles.boldLabel );
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                PrefabWindowUtility.DrawPropertyComparison( originalProp, itemProp );
                            }
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                GUILayout.FlexibleSpace( );
                                ApplyButton( itemProp, prefabFilePath );
                                RevertButton( itemProp );
                                RevertSameValueButton( itemSerializedObject, originalSerializedObject, modify );
                            }
                        }
                    }
                }
            }

            EditorGUILayout.EndScrollView( );
        }

        string GetGameObjectPath( GameObject go ) {
            if ( go == null ) return "";
            var path = go.name;
            var parent = go.transform.parent;
            while ( parent != null && parent.gameObject != rootObj ) {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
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

            // ヘッダー（上部固定）
            DrawHeader( );
            PrefabWindowUtility.DrawSeparator( 2 );

            // メインコンテンツエリア（左右分割）
            float panelHeight = position.height - HEADER_HEIGHT - 10;
            var panelRect = EditorGUILayout.GetControlRect( false, panelHeight );

            // 左右分割レイアウト
            GUILayout.BeginArea( panelRect );
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                // 左パネル
                DrawLeftPanel( panelHeight );

                // 分割バー
                DrawDivider( new Rect( 0, 0, position.width, panelHeight ) );

                // 右パネル
                GUILayout.Space( DIVIDER_WIDTH );
                DrawRightPanel( panelHeight );
            }
            GUILayout.EndArea( );
        }
    }
}
#endif