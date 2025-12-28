#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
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

        public PrefabHierarchyLayer( GameObject prefab, string assetPath, PrefabAssetType assetType ) {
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
        public static readonly Color SEPARATOR_COLOR = new Color( 0.5f, 0.5f, 0.5f, 1 );

        /// <summary>
        /// BlendShapeプロパティパスを解析するための正規表現
        /// </summary>
        public static readonly Regex BlendShapeRegex = new Regex( @"m_BlendShapeWeights.Array.data\[(\d+)\]" );

        /// <summary>
        /// tがrootの子孫（または自身）かどうかを判定
        /// </summary>
        public static bool IsRecursiveChild( Transform root, Transform t ) {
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

        /// <summary>
        /// 区切り線を描画
        /// </summary>
        public static void DrawSeparator( float height = 1 ) {
            var rect = EditorGUILayout.GetControlRect( GUILayout.Height( 10 ) );
            rect = EditorGUI.IndentedRect( rect );
            rect.y += rect.height / 2 - height / 2;
            rect.height = height;
            EditorGUI.DrawRect( rect, SEPARATOR_COLOR );
        }

        /// <summary>
        /// BlendShapeプロパティパスからラベルを生成
        /// </summary>
        /// <param name="propertyPath">プロパティパス</param>
        /// <param name="skinnedMeshRenderer">SkinnedMeshRenderer（BlendShape名取得用）</param>
        /// <returns>ラベル用GUIContent</returns>
        public static GUIContent GetPropertyLabel( string propertyPath, Object instanceObject ) {
            var match = BlendShapeRegex.Match( propertyPath );
            if ( match.Success && instanceObject is SkinnedMeshRenderer skinnedMeshRenderer ) {
                var blendShapeIndex = int.Parse( match.Groups[1].Value );
                var blendShapeName = skinnedMeshRenderer.sharedMesh.GetBlendShapeName( blendShapeIndex );
                var label = $"BlendShape[{blendShapeIndex}]: {blendShapeName}";
                var tooltip = $"{propertyPath}: {blendShapeName}";
                return new GUIContent( label, tooltip );
            }
            return new GUIContent( propertyPath, propertyPath );
        }

        /// <summary>
        /// プロパティ値を描画（nullの場合は"null"を表示）
        /// </summary>
        public static void DrawPropertyValue( SerializedProperty prop ) {
            if ( prop == null ) {
                EditorGUILayout.LabelField( "null" );
            } else {
                EditorGUILayout.PropertyField( prop, GUIContent.none, true );
            }
        }

        /// <summary>
        /// プロパティ比較を描画（original -> instance）
        /// </summary>
        public static void DrawPropertyComparison( SerializedProperty originalProp, SerializedProperty instanceProp ) {
            EditorGUI.BeginDisabledGroup( true );
            DrawPropertyValue( originalProp );
            EditorGUILayout.LabelField( " -> ", GUILayout.Width( 50 ) );
            DrawPropertyValue( instanceProp );
            EditorGUI.EndDisabledGroup( );
        }

        /// <summary>
        /// セクションヘッダーを描画
        /// </summary>
        public static void DrawSectionHeader( string title ) {
            DrawSeparator( );
            EditorGUILayout.LabelField( title, EditorStyles.boldLabel );
        }

        /// <summary>
        /// 折り畳み可能なセクションヘッダーを描画
        /// </summary>
        /// <param name="title">セクションタイトル</param>
        /// <param name="foldout">現在の折り畳み状態</param>
        /// <param name="itemCount">項目数（タイトルに表示）</param>
        /// <returns>新しい折り畳み状態</returns>
        public static bool DrawFoldableSectionHeader( string title, bool foldout, int itemCount = -1 ) {
            DrawSeparator( );
            var displayTitle = itemCount >= 0 ? $"{title} ({itemCount})" : title;
            return EditorGUILayout.Foldout( foldout, displayTitle, true, EditorStyles.foldoutHeader );
        }

        /// <summary>
        /// Prefab Variantの継承チェーンを取得（ルートから現在のPrefabまで）
        /// </summary>
        /// <param name="prefabAsset">対象のPrefabアセット</param>
        /// <returns>継承チェーン（ルートが先頭、現在のPrefabが末尾）</returns>
        public static List<PrefabHierarchyLayer> GetPrefabHierarchy( GameObject prefabAsset ) {
            var hierarchy = new List<PrefabHierarchyLayer>( );
            if ( prefabAsset == null ) {
                return hierarchy;
            }

            var current = prefabAsset;
            while ( current != null ) {
                var path = AssetDatabase.GetAssetPath( current );
                var type = PrefabUtility.GetPrefabAssetType( current );
                hierarchy.Insert( 0, new PrefabHierarchyLayer( current, path, type ) );

                var parent = PrefabUtility.GetCorrespondingObjectFromSource( current );
                if ( parent == current ) {
                    break;
                }
                current = parent;
            }
            return hierarchy;
        }

        /// <summary>
        /// PrefabAssetTypeを短い表示名に変換
        /// </summary>
        public static string GetPrefabTypeShortName( PrefabAssetType type ) {
            switch ( type ) {
                case PrefabAssetType.Regular:
                    return "Prefab";
                case PrefabAssetType.Variant:
                    return "Variant";
                case PrefabAssetType.Model:
                    return "Model";
                case PrefabAssetType.MissingAsset:
                    return "Missing";
                default:
                    return type.ToString( );
            }
        }

        /// <summary>
        /// PropertyModificationをターゲットオブジェクトごとにグループ化
        /// </summary>
        public static Dictionary<Object, List<PropertyModification>> GroupPropertyModificationsByTarget( PropertyModification[] modifications ) {
            var result = new Dictionary<Object, List<PropertyModification>>( );
            if ( modifications == null ) return result;

            foreach ( var item in modifications ) {
                if ( item.target == null ) continue;

                if ( !result.TryGetValue( item.target, out var list ) ) {
                    list = new List<PropertyModification>( );
                    result.Add( item.target, list );
                }
                list.Add( item );
            }
            return result;
        }

        /// <summary>
        /// コンポーネントリストから重複する型を排除し、型名でソート
        /// </summary>
        public static List<Component> GetUniqueComponentTypesSorted( IEnumerable<Component> components ) {
            var result = new List<Component>( );
            foreach ( var item in components ) {
                if ( item == null ) continue;
                if ( !result.Any( v => v.GetType( ) == item.GetType( ) ) ) {
                    result.Add( item );
                }
            }
            result.Sort( ( a, b ) => System.Collections.Generic.Comparer<string>.Default.Compare( a.GetType( ).Name, b.GetType( ).Name ) );
            return result;
        }

        /// <summary>
        /// ObjectOverrideでPrefabアセットと同じ値を持つプロパティを取得
        /// </summary>
        public static List<SerializedProperty> GetSameValueProperties(
            ObjectOverride componentOverride,
            Dictionary<Object, List<PropertyModification>> propertyModifications ) {
            if ( componentOverride == null ) return null;

            var original = componentOverride.GetAssetObject( );
            if ( !propertyModifications.TryGetValue( original, out var list ) ) {
                return null;
            }

            var sameValues = new List<SerializedProperty>( );
            var instanceSerializedObject = new SerializedObject( componentOverride.instanceObject );
            var assetSerializedObject = new SerializedObject( original );

            foreach ( var item in list ) {
                var instanceProp = instanceSerializedObject.FindProperty( item.propertyPath );
                var assetProp = assetSerializedObject.FindProperty( item.propertyPath );
                if ( instanceProp == null || assetProp == null ) continue;

                if ( SerializedProperty.DataEquals( instanceProp, assetProp ) ) {
                    sameValues.Add( instanceProp );
                }
            }
            return sameValues;
        }

        /// <summary>
        /// GameObjectの階層パスを取得（rootObjまで）
        /// </summary>
        public static string GetGameObjectPath( GameObject go, GameObject rootObj ) {
            if ( go == null ) return "";
            var path = go.name;
            var parent = go.transform.parent;
            while ( parent != null && parent.gameObject != rootObj ) {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }
    }
}

#endif
