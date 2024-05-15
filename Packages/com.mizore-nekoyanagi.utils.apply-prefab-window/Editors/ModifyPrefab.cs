#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Linq;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public static class ModifyPrefab {
        public enum ModifyMode {
            Apply, Revert, RevertSameValue
        }
        public static void ModifyPrefab_All( ModifyMode mode ) {
            switch ( mode ) {
                case ModifyMode.Apply:
                    var prefabFilrPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot( rootObj );
                    Debug.Log( "Prefab FilePath: " + prefabFilrPath );
                    log.Add( "Apply Start: " + selectedObj );
                    log.Add( "Prefab FilePath: " + prefabFilrPath );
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
                ModifyPrefab_AddGameObjects( mode );
            }
            if ( addComponents && mode != ModifyMode.RevertSameValue ) {
                ModifyPrefab_AddComponents( mode );
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects && mode != ModifyMode.RevertSameValue ) {
                ModifyPrefab_RemoveGameObjects( mode );
            }
#endif
            if ( removeComponents && mode != ModifyMode.RevertSameValue ) {
                ModifyPrefab_RemoveComponents( mode );
            }
            if ( objectOverrides ) {
                ModifyPrefab_ObjectOverrides( mode );
            }
            if ( componentOverrides ) {
                ModifyPrefab_ComponentOverrides( mode );
            }
            if ( mode == ModifyMode.Apply ) {
                Debug.Log( "Apply Finished" );
                log.Add( "Apply Finished" );
            } else {
                Debug.Log( "Revert Finished" );
                log.Add( "Revert Finished" );
            }
        }
        public static void ModifyPrefab_AddGameObjects( ModifyMode mode ) {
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
        public static void ModifyPrefab_AddComponents( ModifyMode mode ) {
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
        public static void ModifyPrefab_RemoveGameObjects( ModifyMode mode ) {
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
        public static void ModifyPrefab_RemoveComponents( ModifyMode mode ) {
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
        public static void ModifyPrefab_ObjectOverrides( ModifyMode mode ) {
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
        public static void ModifyPrefab_ComponentOverrides( ModifyMode mode ) {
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
    }
}
#endif