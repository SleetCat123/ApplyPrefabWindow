#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Text.RegularExpressions;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    /// <summary>
    /// ApplyPrefabWindow用のstaticユーティリティ
    /// </summary>
    internal static class PrefabWindowUtility {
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
            EditorGUI.DrawRect( rect, new Color( 0.5f, 0.5f, 0.5f, 1 ) );
        }
    }
}
#endif
