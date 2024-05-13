#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using System.Linq;
using UnityEditor.SceneManagement;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public class ApplyPrefabWindow : EditorWindow {
        class PrefabInfo {
            public GameObject prefab;
            public string prefabPath;
            public PrefabAssetType prefabType;
            public bool IsOverwritable => prefabType == PrefabAssetType.Regular || prefabType == PrefabAssetType.Variant;
        }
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

        string prefabFilePath;
        GameObject prefabFileAsset;

        GameObject selectedObj;
        GameObject rootObj;
        List<PrefabInfo> variantPrefabParents = new List<PrefabInfo>();
        PrefabInfo applyTargetObj;
        string prefabTypeStr;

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
            variantPrefabParents.Clear( );
            applyTargetObj = null;
        }

        public void UpdateModifiedList( ) {
            if ( EditorApplication.isPlaying ) {
                ClearModifiedList( );
                return;
            }
            if ( selectedObj == null ) {
                ClearModifiedList( );
                return;
            }
            rootObj = PrefabUtility.GetNearestPrefabInstanceRoot( selectedObj );
            if ( rootObj == null ) {
                ClearModifiedList( );
                return;
            }
            var prefabType = PrefabUtility.GetPrefabAssetType( rootObj );
            prefabTypeStr = prefabType.ToString( );
            prefabFilePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot( rootObj );
            prefabFileAsset = AssetDatabase.LoadAssetAtPath<GameObject>( prefabFilePath );

            variantPrefabParents.Clear( );
            var info = new PrefabInfo {
                prefab = rootObj,
                prefabPath = AssetDatabase.GetAssetPath( rootObj ),
                prefabType = prefabType
            };
            applyTargetObj = info;
            variantPrefabParents.Add( info );
            GameObject temp = rootObj;
            var tempPrefabType = prefabType;
            while ( tempPrefabType == PrefabAssetType.Variant ) {
                temp = PrefabUtility.GetCorrespondingObjectFromSource( temp );
                tempPrefabType = PrefabUtility.GetPrefabAssetType( temp );
                var path = AssetDatabase.GetAssetPath( temp );
                variantPrefabParents.Add( new PrefabInfo {
                    prefab = temp,
                    prefabPath = path,
                    prefabType = tempPrefabType
                } );
            }

            if ( addGameObjects ) {
                addedObjectsList = PrefabUtility.GetAddedGameObjects( rootObj );
                addedObjectsList = addedObjectsList.Where( v => IsRecursiveChild( selectedObj.transform, v.instanceGameObject.transform ) );
            }
            var modifiedComponents = new List<Component>();
            if ( addComponents ) {
                addedComponentsList = PrefabUtility.GetAddedComponents( rootObj );
                addedComponentsList = addedComponentsList.Where( v => IsRecursiveChild( selectedObj.transform, v.instanceComponent.transform ) );

                modifiedComponents.AddRange( addedComponentsList.Select( v => v.instanceComponent ) );
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects ) {
                removedObjectsList = PrefabUtility.GetRemovedGameObjects( rootObj );
                removedObjectsList = removedObjectsList.Where( v => IsRecursiveChild( selectedObj.transform, v.parentOfRemovedGameObjectInInstance.transform ) );
            }
#endif
            if ( removeComponents ) {
                removedComponentsList = PrefabUtility.GetRemovedComponents( rootObj );
                removedComponentsList = removedComponentsList.Where( v => IsRecursiveChild( selectedObj.transform, v.containingInstanceGameObject.transform ) );
                modifiedComponents.AddRange( removedComponentsList.Select( v => v.assetComponent ) );
            }
            if ( objectOverrides || componentOverrides ) {
                var list =  PrefabUtility.GetObjectOverrides( rootObj );
                if ( objectOverrides ) {
                    objectsOverridesList = list.Where( v => v.instanceObject is GameObject );
                    objectsOverridesList = objectsOverridesList.Where( v => IsRecursiveChild( selectedObj.transform, ( v.instanceObject as GameObject ).transform ) );
                }
                if ( componentOverrides ) {
                    componentsOverridesList = list.Where( v => v.instanceObject is Component );
                    componentsOverridesList = componentsOverridesList.Where( v => IsRecursiveChild( selectedObj.transform, ( v.instanceObject as Component ).transform ) );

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

        static bool IsRecursiveChild( Transform root, Transform t ) {
            if ( root == t ) {
                return true;
            }
            Transform temp = t;
            while ( temp != null ) {
                temp = temp.parent;
                if ( temp == root ) {
                    return true;
                }
            }
            return false;
        }

        void DrawSeparator( float height = 1 ) {
            var rect = EditorGUILayout.GetControlRect( GUILayout.Height( 10 ) );
            rect = EditorGUI.IndentedRect( rect );
            rect.y += rect.height / 2 - height / 2;
            rect.height = height;
            EditorGUI.DrawRect( rect, new Color( 0.5f, 0.5f, 0.5f, 1 ) );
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
                            bool b = RevertSameValue( item );
                            if ( b ) {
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
                            bool b = RevertSameValue( item );
                            if ( b ) {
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
        bool ApplyButton( Object target, PrefabOverride item ) {
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = new Color( 0.6f, 0.8f, 1 );
            using ( new EditorGUI.DisabledGroupScope( !applyTargetObj.IsOverwritable ) ) {
                bool b = GUILayout.Button( "Apply", GUILayout.Width( 50 ) );
                GUI.backgroundColor = tempColor;
                if ( !b ) {
                    return false;
                }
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
            if ( !GUILayout.Button( "Revert", GUILayout.Width( 50 ) ) ) {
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
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = new Color( 0.6f, 0.8f, 1 );
            using ( new EditorGUI.DisabledGroupScope( !applyTargetObj.IsOverwritable ) ) {
                bool b = GUILayout.Button( "Apply", GUILayout.Width( 50 ) );
                GUI.backgroundColor = tempColor;
                if ( !b ) {
                    return false;
                }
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
            if ( !GUILayout.Button( "Revert", GUILayout.Width( 50 ) ) ) {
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
        bool RevertSameValueButton( ObjectOverride item ) {
            var content = new GUIContent( "Revert Same Value", "prefabファイルと同じ値をRevertします" );
            if ( !GUILayout.Button( content, GUILayout.Width( 120 ) ) ) {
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
            var content = new GUIContent( "Revert Same Value", "prefabファイルと同じ値をRevertします" );
            if ( !GUILayout.Button( content, GUILayout.Width( 120 ) ) ) {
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
        Regex regex_blendShape = new Regex( @"m_BlendShapeWeights.Array.data\[(\d+)\]" );
        private void OnGUI( ) {
            if ( EditorApplication.isPlaying ) {
                EditorGUILayout.HelpBox( "Playモード中は使用できません。\nCannot be used during Play mode.", MessageType.Warning );
                return;
            }
            if ( GUILayout.Button( "Refresh", GUILayout.Width( 100 ) ) ) {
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
            for ( int i = 0; i < variantPrefabParents.Count; i++ ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    var prefabInfo = variantPrefabParents[i];
                    bool isApplyTarget = applyTargetObj.prefab == prefabInfo.prefab;
                    switch ( prefabInfo.prefabType ) {
                        case PrefabAssetType.Regular:
                        case PrefabAssetType.Variant:
                            EditorGUI.BeginChangeCheck( );
                            isApplyTarget = EditorGUILayout.Toggle( isApplyTarget, EditorStyles.radioButton, GUILayout.Width( 20 ) );
                            if ( EditorGUI.EndChangeCheck( ) && isApplyTarget ) {
                                applyTargetObj = prefabInfo;
                            }
                            break;
                        default:
                            EditorGUI.BeginDisabledGroup( true );
                            isApplyTarget = EditorGUILayout.Toggle( isApplyTarget, EditorStyles.radioButton, GUILayout.Width( 20 ) );
                            EditorGUI.EndDisabledGroup( );
                            break;
                    }

                    if ( i == 0 ) {
                        EditorGUILayout.PrefixLabel( "Target" );
                    } else {
                        var label = $"Variant Parent {i}";
                        switch ( prefabInfo.prefabType ) {
                            case PrefabAssetType.Regular:
                                //label += " (Regular)";
                                break;
                            case PrefabAssetType.Variant:
                                //label += " (Variant)";
                                break;
                            case PrefabAssetType.Model:
                                label += " (Model)";
                                break;
                            case PrefabAssetType.MissingAsset:
                                label += " (Missing)";
                                break;
                            case PrefabAssetType.NotAPrefab:
                                label += " (NotAPrefab)";
                                break;
                        }
                        EditorGUILayout.PrefixLabel( label );
                    }
                    var icon = AssetPreview.GetMiniThumbnail(prefabInfo.prefab );
                    var rect = EditorGUILayout.GetControlRect( GUILayout.Width( 300 ) );
                    if ( GUI.Button( rect, new GUIContent( prefabInfo.prefab.name, icon ), EditorStyles.objectField ) ) {
                        EditorGUIUtility.PingObject( prefabInfo.prefab );
                        //Selection.activeObject = prefab;
                    }
                    if ( GUILayout.Button( prefabInfo.prefabPath, EditorStyles.objectField ) ) {
                        EditorGUIUtility.PingObject( prefabInfo.prefab );
                    }
                }
            }
            EditorGUILayout.LabelField( "Prefab Type", prefabTypeStr );
            DrawSeparator( );
            using ( new EditorGUILayout.HorizontalScope( ) ) {
                EditorGUILayout.PrefixLabel( "Selected" );
                var icon = AssetPreview.GetMiniThumbnail( selectedObj );
                var rect = EditorGUILayout.GetControlRect( );
                if ( GUI.Button( rect, new GUIContent( selectedObj.name, icon ), EditorStyles.objectField ) ) {
                    EditorGUIUtility.PingObject( selectedObj );
                }
            }
            if ( !applyTargetObj.IsOverwritable ) {
                EditorGUILayout.HelpBox( "prefabファイルとして保存されていないオブジェクトはApplyできません。", MessageType.Warning );
            }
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
            DrawSeparator( );

            confirmWhenApply = EditorGUILayout.Toggle( "Confirm When Apply", confirmWhenApply );
            confirmWhenRevert = EditorGUILayout.Toggle( "Confirm When Revert", confirmWhenRevert );

            DrawSeparator( 3 );
            scroll = EditorGUILayout.BeginScrollView( scroll );
            if ( firstComponents.Any( ) ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    EditorGUILayout.LabelField( "Components:", EditorStyles.boldLabel );
                    if ( ignoreComponents.Count != 0 ) {
                        if ( GUILayout.Button( "Reset Selection", GUILayout.Width( 100 ) ) ) {
                            ignoreComponents.Clear( );
                        }
                    }
                }
                foreach ( var item in firstComponents ) {
                    var rect = EditorGUILayout.GetControlRect();
                    var width = rect.width;

                    var icon = AssetPreview.GetMiniThumbnail(item);
                    rect.width = 15;
                    GUI.DrawTexture( rect, icon );

                    rect.x += rect.width;
                    rect.width = width - rect.width;
                    var componentName = item.GetType( ).Name;
                    EditorGUI.BeginChangeCheck( );
                    var b = EditorGUI.Toggle( rect, componentName, !ignoreComponents.Contains( componentName ) );
                    if ( EditorGUI.EndChangeCheck( ) ) {
                        if ( b ) {
                            if ( ignoreComponents.Contains( componentName ) ) {
                                ignoreComponents.Remove( componentName );
                            }
                        } else {
                            ignoreComponents.Add( componentName );
                        }
                    }
                }
            }

            bool any = false;
            if ( addGameObjects && addedObjectsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Added GameObjects:", EditorStyles.boldLabel );
                foreach ( var item in addedObjectsList ) {
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        using ( new EditorGUI.DisabledScope( true ) ) {
                            EditorGUILayout.ObjectField( item.instanceGameObject, typeof( GameObject ), true );
                        }
                        ApplyButton( item.instanceGameObject, item );
                        RevertButton( item.instanceGameObject, item );
                    }
                }
            }
            if ( addComponents && addedComponentsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Added Components:", EditorStyles.boldLabel );
                foreach ( var item in addedComponentsList ) {
                    if ( ignoreComponents.Contains( item.instanceComponent.GetType( ).Name ) ) {
                        continue;
                    }
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        using ( new EditorGUI.DisabledScope( true ) ) {
                            EditorGUILayout.ObjectField( item.instanceComponent, typeof( Component ), true );
                        }
                        ApplyButton( item.instanceComponent, item );
                        RevertButton( item.instanceComponent, item );
                    }
                }
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects && removedObjectsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Removed GameObjects:", EditorStyles.boldLabel );
                foreach ( var item in removedObjectsList ) {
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
#endif
            if ( removeComponents && removedComponentsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Removed Components:", EditorStyles.boldLabel );
                foreach ( var item in removedComponentsList ) {
                    if ( ignoreComponents.Contains( item.assetComponent.GetType( ).Name ) ) {
                        continue;
                    }
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        using ( new EditorGUI.DisabledScope( true ) ) {
                            EditorGUILayout.ObjectField( item.assetComponent, typeof( Component ), true );
                        }
                        ApplyButton( item.assetComponent, item );
                        RevertButton( item.assetComponent, item );
                    }
                }
            }
            if ( objectOverrides && objectsOverridesList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Object Overrides:", EditorStyles.boldLabel );
                foreach ( var item in objectsOverridesList ) {
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        using ( new EditorGUI.DisabledScope( true ) ) {
                            EditorGUILayout.ObjectField( item.instanceObject, typeof( GameObject ), true );
                        }
                        ApplyButton( item.instanceObject, item );
                        RevertButton( item.instanceObject, item );
                        RevertSameValueButton( item );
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
                                EditorGUILayout.LabelField( new GUIContent( modify.propertyPath, modify.propertyPath ) );
                                EditorGUI.BeginDisabledGroup( true );
                                EditorGUILayout.PropertyField( originalProp, GUIContent.none, true );
                                EditorGUILayout.LabelField( " -> ", GUILayout.Width( 50 ) );
                                EditorGUILayout.PropertyField( itemProp, GUIContent.none, true );
                                EditorGUI.EndDisabledGroup( );
                                ApplyButton( itemProp, prefabFilePath );
                                RevertButton( itemProp );
                                RevertSameValueButton( itemSerializedObject, originalSerializedObject, modify );
                            }
                        }
                    }
                    EditorGUI.indentLevel--;
                }
            }
            if ( componentOverrides && componentsOverridesList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Component Overrides:", EditorStyles.boldLabel );
                foreach ( var item in componentsOverridesList ) {
                    if ( ignoreComponents.Contains( item.instanceObject.GetType( ).Name ) ) {
                        continue;
                    }
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        if ( selectedComponent == item.instanceObject ) {
                            if ( GUILayout.Button( "", GUILayout.Width( 20 ) ) ) {
                                selectedComponent = null;
                            }
                        } else {
                            var c = GUI.color;
                            GUI.color = Color.gray;
                            if ( GUILayout.Button( "", GUILayout.Width( 20 ) ) ) {
                                selectedComponent = item.instanceObject;
                            }
                            GUI.color = c;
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
                    // Property
                    EditorGUI.indentLevel++;
                    List<PropertyModification> list;
                    if ( propertyModifications.TryGetValue( original, out list ) ) {
                        foreach ( var modify in list ) {
                            var originalSerializedObject  = new SerializedObject( original );
                            var originalProp = originalSerializedObject.FindProperty(modify.propertyPath);
                            var itemSerializedObject = new SerializedObject( item.instanceObject );
                            var itemProp = itemSerializedObject.FindProperty( modify.propertyPath );
                            using ( new EditorGUILayout.HorizontalScope( ) ) {
                                var match_blendShape = regex_blendShape.Match( modify.propertyPath );
                                if ( match_blendShape.Success ) {
                                    var blendShapeIndex = int.Parse( match_blendShape.Groups[1].Value );
                                    var skinnedMeshRenderer = item.instanceObject as SkinnedMeshRenderer;
                                    var blendShapeName = skinnedMeshRenderer.sharedMesh.GetBlendShapeName( blendShapeIndex );
                                    var blendShapeLabel = $"BlendShape[{blendShapeIndex}]: {blendShapeName}";
                                    var blendShapeLabel2 = $"{modify.propertyPath}: {blendShapeName}";
                                    EditorGUILayout.LabelField( new GUIContent( blendShapeLabel, blendShapeLabel2 ) );
                                } else {
                                    EditorGUILayout.LabelField( new GUIContent( modify.propertyPath, modify.propertyPath ) );
                                }
                                EditorGUI.BeginDisabledGroup( true );
                                if ( originalProp == null ) {
                                    EditorGUILayout.LabelField( "null" );
                                } else {
                                    EditorGUILayout.PropertyField( originalProp, GUIContent.none, true );
                                }
                                EditorGUILayout.LabelField( " -> ", GUILayout.Width( 50 ) );
                                if ( itemProp == null ) {
                                    EditorGUILayout.LabelField( "null" );
                                } else {
                                    EditorGUILayout.PropertyField( itemProp, GUIContent.none, true );
                                }
                                EditorGUI.EndDisabledGroup( );
                                ApplyButton( itemProp, prefabFilePath );
                                RevertButton( itemProp );
                                RevertSameValueButton( itemSerializedObject, originalSerializedObject, modify );
                            }
                        }
                        DrawSeparator( );
                    }
                    EditorGUI.indentLevel--;
                }
            }
            EditorGUILayout.EndScrollView( );
            if ( !any ) {
                EditorGUILayout.HelpBox( "変更された値はありません。\nThere are no changes.", MessageType.Info );
            }

            DrawSeparator( );
            if ( !applyTargetObj.IsOverwritable ) {
                EditorGUILayout.HelpBox( "prefabファイルとして保存されていないオブジェクトはApplyできません。", MessageType.Warning );
            }
            var tempColor = GUI.backgroundColor;
            GUI.backgroundColor = new Color( 0.6f, 0.8f, 1 );
            using ( new EditorGUI.DisabledGroupScope( !applyTargetObj.IsOverwritable ) ) {
                if ( GUILayout.Button( "Apply Children", GUILayout.Height( 40 ) ) && EditorUtility.DisplayDialog( "Apply", "子オブジェクトをPrefabに Apply してもよろしいですか？\n\nAre you sure you want to APPLY children objects to Prefab?", "Apply", "No" ) ) {
                    log.Clear( );
                    ModifyPrefab( ModifyMode.Apply );
                }
            }
            GUI.backgroundColor = tempColor;
            if ( GUILayout.Button( "Revert Children", GUILayout.Height( 40 ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトをRevertしてもよろしいですか？\n\nAre you sure you want to Revert children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab( ModifyMode.Revert );
            }
            if ( GUILayout.Button( "Revert Same Value Children", GUILayout.Height( 40 ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトの同じ値をRevertしてもよろしいですか？\n\nAre you sure you want to Revert Same Value children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab( ModifyMode.RevertSameValue );
            }
            scroll_log = EditorGUILayout.BeginScrollView( scroll_log, GUILayout.MaxHeight( 200 ) );
            foreach ( var item in log ) {
                EditorGUILayout.LabelField( item );
            }
            EditorGUILayout.EndScrollView( );
        }
    }
}
#endif