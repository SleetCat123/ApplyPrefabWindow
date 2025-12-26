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

        // UIサイズ定数
        private const float BUTTON_WIDTH_SMALL = 50f;
        private const float BUTTON_WIDTH_MEDIUM = 100f;
        private const float BUTTON_WIDTH_LARGE = 120f;
        private const float BUTTON_HEIGHT_LARGE = 40f;
        private const float LOG_SCROLL_MAX_HEIGHT = 200f;
        private const float TOGGLE_BUTTON_WIDTH = 20f;

        // メッセージ定数
        private const string MSG_CANNOT_APPLY_NOT_SAVED = "prefabファイルとして保存されていないオブジェクトはApplyできません。";

        Vector2 scroll;
        Vector2 scroll_log;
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
        #endregion

        private void OnGUI( ) {
            if ( EditorApplication.isPlaying ) {
                EditorGUILayout.HelpBox( "Playモード中は使用できません。\nCannot be used during Play mode.", MessageType.Warning );
                return;
            }
            if ( GUILayout.Button( "Refresh", GUILayout.Width( BUTTON_WIDTH_MEDIUM ) ) ) {
                UpdateModifiedList( );
            }
            if ( selectedObj == null || EditorUtility.IsPersistent( selectedObj ) ) {
                EditorGUILayout.HelpBox( "シーン上にあるGameObjectを選択してください。\nSelect a GameObject on the scene.", MessageType.Warning );
                return;
            }
            if ( rootObj == null ) {
                EditorGUILayout.HelpBox( "prefabに属しているオブジェクトを選択してください。\nSelect the objects belonging to the prefab.", MessageType.Warning );
                return;
            }

            DrawPrefabInfo( );
            DrawFilterToggles( );
            PrefabWindowUtility.DrawSeparator( );
            DrawConfirmOptions( );

            PrefabWindowUtility.DrawSeparator( 3 );
            scroll = EditorGUILayout.BeginScrollView( scroll );
            DrawComponentFilter( );

            bool any = false;
            if ( addGameObjects && addedObjectsList.Any( ) ) {
                any = true;
                var addedList = addedObjectsList.ToList( );
                foldoutAddedGameObjects = PrefabWindowUtility.DrawFoldableSectionHeader( "Added GameObjects", foldoutAddedGameObjects, addedList.Count );
                if ( foldoutAddedGameObjects ) {
                    foreach ( var item in addedList ) {
                        using ( new EditorGUILayout.HorizontalScope( ) ) {
                            using ( new EditorGUI.DisabledScope( true ) ) {
                                EditorGUILayout.ObjectField( item.instanceGameObject, typeof( GameObject ), true );
                            }
                            ApplyButton( item.instanceGameObject, item );
                            RevertButton( item.instanceGameObject, item );
                        }
                    }
                }
            }
            if ( addComponents && addedComponentsList.Any( ) ) {
                var filteredList = addedComponentsList.Where( v => !ignoreComponents.Contains( v.instanceComponent.GetType( ).Name ) ).ToList( );
                if ( filteredList.Any( ) ) {
                    any = true;
                    foldoutAddedComponents = PrefabWindowUtility.DrawFoldableSectionHeader( "Added Components", foldoutAddedComponents, filteredList.Count );
                    if ( foldoutAddedComponents ) {
                        foreach ( var item in filteredList ) {
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                using ( new EditorGUI.DisabledScope( true ) ) {
                                    EditorGUILayout.ObjectField( item.instanceComponent, typeof( Component ), true );
                                }
                                ApplyButton( item.instanceComponent, item );
                                RevertButton( item.instanceComponent, item );
                            }
                        }
                    }
                }
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects && removedObjectsList.Any( ) ) {
                any = true;
                var removedObjList = removedObjectsList.ToList( );
                foldoutRemovedGameObjects = PrefabWindowUtility.DrawFoldableSectionHeader( "Removed GameObjects", foldoutRemovedGameObjects, removedObjList.Count );
                if ( foldoutRemovedGameObjects ) {
                    foreach ( var item in removedObjList ) {
                        using ( new EditorGUILayout.HorizontalScope( ) ) {
                            var objName = item.assetGameObject.name;
                            var objIcon = AssetPreview.GetMiniThumbnail( item.assetGameObject );
                            var content = new GUIContent( objName, objIcon, objName);
                            var rect = EditorGUILayout.GetControlRect( );
                            if ( GUI.Button( rect, content, EditorStyles.objectField ) ) {
                                EditorGUIUtility.PingObject( item.parentOfRemovedGameObjectInInstance );
                            }
                            ApplyButton( item.assetGameObject, item );
                            RevertButton( item.assetGameObject, item );
                        }
                    }
                }
            }
#endif
            if ( removeComponents && removedComponentsList.Any( ) ) {
                var filteredRemovedList = removedComponentsList.Where( v => !ignoreComponents.Contains( v.assetComponent.GetType( ).Name ) ).ToList( );
                if ( filteredRemovedList.Any( ) ) {
                    any = true;
                    foldoutRemovedComponents = PrefabWindowUtility.DrawFoldableSectionHeader( "Removed Components", foldoutRemovedComponents, filteredRemovedList.Count );
                    if ( foldoutRemovedComponents ) {
                        foreach ( var item in filteredRemovedList ) {
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                using ( new EditorGUI.DisabledScope( true ) ) {
                                    EditorGUILayout.ObjectField( item.assetComponent, typeof( Component ), true );
                                }
                                ApplyButton( item.assetComponent, item );
                                RevertButton( item.assetComponent, item );
                            }
                        }
                    }
                }
            }
            if ( objectOverrides && objectsOverridesList.Any( ) ) {
                any = true;
                var objOverridesList = objectsOverridesList.ToList( );
                foldoutObjectOverrides = PrefabWindowUtility.DrawFoldableSectionHeader( "Object Overrides", foldoutObjectOverrides, objOverridesList.Count );
                if ( foldoutObjectOverrides ) {
                    foreach ( var item in objOverridesList ) {
                        using ( new EditorGUILayout.HorizontalScope( ) ) {
                            if ( selectedObjectOverride == item.instanceObject ) {
                                if ( GUILayout.Button( "", GUILayout.Width( TOGGLE_BUTTON_WIDTH ) ) ) {
                                    selectedObjectOverride = null;
                                }
                            } else {
                                var originalColor = GUI.color;
                                GUI.color = UNSELECTED_BUTTON_COLOR;
                                if ( GUILayout.Button( "", GUILayout.Width( TOGGLE_BUTTON_WIDTH ) ) ) {
                                    selectedObjectOverride = item.instanceObject;
                                }
                                GUI.color = originalColor;
                            }
                            using ( new EditorGUI.DisabledScope( true ) ) {
                                EditorGUILayout.ObjectField( item.instanceObject, typeof( GameObject ), true );
                            }
                            ApplyButton( item.instanceObject, item );
                            RevertButton( item.instanceObject, item );
                            RevertSameValueButton( item );
                        }
                        if ( selectedObjectOverride != item.instanceObject ) {
                            continue;
                        }
                        var original = item.GetAssetObject( );
                        EditorGUI.indentLevel++;
                        List<PropertyModification> list;
                        if ( propertyModifications.TryGetValue( original, out list ) ) {
                            foreach ( var modify in list ) {
                                var originalSerializedObject  = new SerializedObject( original );
                                var originalProp = originalSerializedObject.FindProperty(modify.propertyPath);
                                var itemSerializedObject = new SerializedObject( item.instanceObject );
                                var itemProp = itemSerializedObject.FindProperty( modify.propertyPath );
                                using ( new EditorGUILayout.HorizontalScope( ) ) {
                                    EditorGUILayout.LabelField( PrefabWindowUtility.GetPropertyLabel( modify.propertyPath, item.instanceObject ) );
                                    PrefabWindowUtility.DrawPropertyComparison( originalProp, itemProp );
                                    ApplyButton( itemProp, prefabFilePath );
                                    RevertButton( itemProp );
                                    RevertSameValueButton( itemSerializedObject, originalSerializedObject, modify );
                                }
                            }
                            PrefabWindowUtility.DrawSeparator( );
                        }
                        EditorGUI.indentLevel--;
                    }
                }
            }
            if ( componentOverrides && componentsOverridesList.Any( ) ) {
                var filteredCompOverridesList = componentsOverridesList.Where( v => !ignoreComponents.Contains( v.instanceObject.GetType( ).Name ) ).ToList( );
                if ( filteredCompOverridesList.Any( ) ) {
                    any = true;
                    foldoutComponentOverrides = PrefabWindowUtility.DrawFoldableSectionHeader( "Component Overrides", foldoutComponentOverrides, filteredCompOverridesList.Count );
                    if ( foldoutComponentOverrides ) {
                        foreach ( var item in filteredCompOverridesList ) {
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                if ( selectedComponent == item.instanceObject ) {
                                    if ( GUILayout.Button( "", GUILayout.Width( TOGGLE_BUTTON_WIDTH ) ) ) {
                                        selectedComponent = null;
                                    }
                                } else {
                                    var originalColor = GUI.color;
                                    GUI.color = UNSELECTED_BUTTON_COLOR;
                                    if ( GUILayout.Button( "", GUILayout.Width( TOGGLE_BUTTON_WIDTH ) ) ) {
                                        selectedComponent = item.instanceObject;
                                    }
                                    GUI.color = originalColor;
                                }
                                using ( new EditorGUI.DisabledScope( true ) ) {
                                    EditorGUILayout.ObjectField( item.instanceObject, typeof( Object ), true );
                                }
                                ApplyButton( item.instanceObject, item );
                                RevertButton( item.instanceObject, item );
                                RevertSameValueButton( item );
                            }
                            var original = item.GetAssetObject( );
                            if ( selectedComponent != item.instanceObject ) {
                                continue;
                            }
                            EditorGUI.indentLevel++;
                            List<PropertyModification> list;
                            if ( propertyModifications.TryGetValue( original, out list ) ) {
                                foreach ( var modify in list ) {
                                    var originalSerializedObject  = new SerializedObject( original );
                                    var originalProp = originalSerializedObject.FindProperty(modify.propertyPath);
                                    var itemSerializedObject = new SerializedObject( item.instanceObject );
                                    var itemProp = itemSerializedObject.FindProperty( modify.propertyPath );
                                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                                        EditorGUILayout.LabelField( PrefabWindowUtility.GetPropertyLabel( modify.propertyPath, item.instanceObject ) );
                                        PrefabWindowUtility.DrawPropertyComparison( originalProp, itemProp );
                                        ApplyButton( itemProp, prefabFilePath );
                                        RevertButton( itemProp );
                                        RevertSameValueButton( itemSerializedObject, originalSerializedObject, modify );
                                    }
                                }
                                PrefabWindowUtility.DrawSeparator( );
                            }
                            EditorGUI.indentLevel--;
                        }
                    }
                }
            }
            EditorGUILayout.EndScrollView( );
            if ( !any ) {
                EditorGUILayout.HelpBox( "変更された値はありません。\nThere are no changes.", MessageType.Info );
            }

            DrawActionButtons( );
            DrawLogSection( );
        }
    }
}
#endif