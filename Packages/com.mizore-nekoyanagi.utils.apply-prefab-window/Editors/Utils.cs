#if UNITY_EDITOR
using UnityEngine;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public static class Utils {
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
    }
}
#endif