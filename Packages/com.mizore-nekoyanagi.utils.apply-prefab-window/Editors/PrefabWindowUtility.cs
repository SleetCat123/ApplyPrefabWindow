#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Text.RegularExpressions;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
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
    }
}

#endif
