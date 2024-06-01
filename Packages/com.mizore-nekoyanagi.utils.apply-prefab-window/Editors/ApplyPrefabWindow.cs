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
        HashSet<string> ignoreComponents = new HashSet<string>();

        ModifiedList modifiedList = new ModifiedList();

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

        void DrawSeparator( float height = 1 ) {
            var rect = EditorGUILayout.GetControlRect( GUILayout.Height( 10 ) );
            rect = EditorGUI.IndentedRect( rect );
            rect.y += rect.height / 2 - height / 2;
            rect.height = height;
            EditorGUI.DrawRect( rect, new Color( 0.5f, 0.5f, 0.5f, 1 ) );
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
            modifiedList.UpdateModifiedList( );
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
            modifiedList.UpdateModifiedList( );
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
            modifiedList.UpdateModifiedList( );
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
            modifiedList.UpdateModifiedList( );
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
                modifiedList.UpdateModifiedList( );
                Repaint( );
            }
        }
        void OnHierarchyChange( ) {
            modifiedList.UpdateModifiedList( );
            Repaint( );
        }
        private void OnFocus( ) {
            modifiedList.UpdateModifiedList( );
        }
        List<SerializedProperty> GetSameValues( ObjectOverride componentOverride ) {
            List<PropertyModification> list;
            var original = componentOverride.GetAssetObject( );
            if ( !modifiedList.propertyModifications.TryGetValue( original, out list ) ) {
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
            modifiedList.UpdateModifiedList( );
            return true;
        }
        Regex regex_blendShape = new Regex( @"m_BlendShapeWeights.Array.data\[(\d+)\]" );
        private void OnGUI( ) {
            if ( EditorApplication.isPlaying ) {
                EditorGUILayout.HelpBox( "Playモード中は使用できません。\nCannot be used during Play mode.", MessageType.Warning );
                return;
            }
            if ( GUILayout.Button( "Refresh", GUILayout.Width( 100 ) ) ) {
                modifiedList.UpdateModifiedList( );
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

                    string label;
                    if ( i == 0 ) {
                        label = "Target";
                    } else {
                        label = $"Variant Parent {i}";
                    }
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

            modifiedList.AddGameObjects = EditorGUILayout.Toggle( "Add GameObjects", modifiedList.AddGameObjects );
            modifiedList.AddComponents = EditorGUILayout.Toggle( "Add Components", modifiedList.AddComponents );
#if UNITY_2022_1_OR_NEWER
            modifiedList.RemoveGameObjects = EditorGUILayout.Toggle( "Remove GameObjects", modifiedList.RemoveGameObjects );
#endif
            modifiedList.RemoveComponents = EditorGUILayout.Toggle( "Remove Components", modifiedList.RemoveComponents );
            modifiedList.ObjectOverrides = EditorGUILayout.Toggle( "Object Overrides", modifiedList.ObjectOverrides );
            modifiedList.ComponentOverrides = EditorGUILayout.Toggle( "Component Overrides", modifiedList.ComponentOverrides );

            DrawSeparator( );

            confirmWhenApply = EditorGUILayout.Toggle( "Confirm When Apply", confirmWhenApply );
            confirmWhenRevert = EditorGUILayout.Toggle( "Confirm When Revert", confirmWhenRevert );

            DrawSeparator( 3 );
            scroll = EditorGUILayout.BeginScrollView( scroll );
            if ( modifiedList.firstComponents.Any( ) ) {
                using ( new EditorGUILayout.HorizontalScope( ) ) {
                    EditorGUILayout.LabelField( "Components:", EditorStyles.boldLabel );
                    if ( ignoreComponents.Count != 0 ) {
                        if ( GUILayout.Button( "Reset Selection", GUILayout.Width( 100 ) ) ) {
                            ignoreComponents.Clear( );
                        }
                    }
                }
                foreach ( var item in modifiedList.firstComponents ) {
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
            if ( modifiedList.AddGameObjects && modifiedList.addedObjectsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Added GameObjects:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.addedObjectsList ) {
                    using ( new EditorGUILayout.HorizontalScope( ) ) {
                        using ( new EditorGUI.DisabledScope( true ) ) {
                            EditorGUILayout.ObjectField( item.instanceGameObject, typeof( GameObject ), true );
                        }
                        ApplyButton( item.instanceGameObject, item );
                        RevertButton( item.instanceGameObject, item );
                    }
                }
            }
            if ( modifiedList.AddComponents && modifiedList.addedComponentsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Added Components:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.addedComponentsList ) {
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
            if ( modifiedList.RemoveGameObjects && modifiedList.removedObjectsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Removed GameObjects:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.removedObjectsList ) {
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
            if ( modifiedList.RemoveComponents && modifiedList.removedComponentsList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Removed Components:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.removedComponentsList ) {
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
            if ( modifiedList.ObjectOverrides && modifiedList.objectsOverridesList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Object Overrides:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.objectsOverridesList ) {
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
                    if ( modifiedList.propertyModifications.TryGetValue( original, out list ) ) {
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
            if ( modifiedList.ComponentOverrides && modifiedList.componentsOverridesList.Any( ) ) {
                any = true;
                DrawSeparator( );
                EditorGUILayout.LabelField( "Component Overrides:", EditorStyles.boldLabel );
                foreach ( var item in modifiedList.componentsOverridesList ) {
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
                    if ( modifiedList.propertyModifications.TryGetValue( original, out list ) ) {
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
                    ModifyPrefab.ModifyPrefab_All( ModifyPrefab.ModifyMode.Apply );
                }
            }
            GUI.backgroundColor = tempColor;
            if ( GUILayout.Button( "Revert Children", GUILayout.Height( 40 ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトをRevertしてもよろしいですか？\n\nAre you sure you want to Revert children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab.ModifyPrefab_All( ModifyPrefab.ModifyMode.Revert );
            }
            if ( GUILayout.Button( "Revert Same Value Children", GUILayout.Height( 40 ) ) && EditorUtility.DisplayDialog( "", "子オブジェクトの同じ値をRevertしてもよろしいですか？\n\nAre you sure you want to Revert Same Value children objects to Prefab?", "Yes", "No" ) ) {
                log.Clear( );
                ModifyPrefab.ModifyPrefab_All( ModifyPrefab.ModifyMode.RevertSameValue );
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