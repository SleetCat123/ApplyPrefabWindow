#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using System.Linq;
using UnityEditor.SceneManagement;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab {
    public class ModifiedList {
        public List<Component> firstComponents = new List<Component>();

        public IEnumerable<AddedGameObject> addedObjectsList = new List<AddedGameObject>();
        public IEnumerable<AddedComponent> addedComponentsList = new List<AddedComponent>();
        public IEnumerable<RemovedComponent> removedComponentsList = new List<RemovedComponent>();
        public IEnumerable<ObjectOverride> objectsOverridesList = new List<ObjectOverride>();
        public IEnumerable<ObjectOverride> componentsOverridesList = new List<ObjectOverride>();
#if UNITY_2022_1_OR_NEWER
        public IEnumerable<RemovedGameObject> removedObjectsList = new List<RemovedGameObject>();
#endif
        public Dictionary<Object, List<PropertyModification>> propertyModifications = new Dictionary<Object, List<PropertyModification>>();

        bool addGameObjects = true;
        bool addComponents = true;
        bool removeComponents = true;
        bool objectOverrides = true;
        bool componentOverrides = true;
#if UNITY_2022_1_OR_NEWER
        bool removeGameObjects = true;
#endif

        public bool AddGameObjects {
            get => addGameObjects;
            set {
                bool isChanged = addGameObjects != value;
                addGameObjects = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
        public bool AddComponents {
            get => addComponents;
            set {
                bool isChanged = addComponents != value;
                addComponents = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
        public bool RemoveComponents {
            get => removeComponents;
            set {
                bool isChanged = removeComponents != value;
                removeComponents = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
        public bool ObjectOverrides {
            get => objectOverrides;
            set {
                bool isChanged = objectOverrides != value;
                objectOverrides = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
        public bool ComponentOverrides {
            get => componentOverrides;
            set {
                bool isChanged = componentOverrides != value;
                componentOverrides = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
        #if UNITY_2022_1_OR_NEWER
        public bool RemoveGameObjects {
            get => removeGameObjects;
            set {
                bool isChanged = removeGameObjects != value;
                removeGameObjects = value;
                if ( isChanged ) {
                    UpdateModifiedList( );
                }
            }
        }
#endif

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
                addedObjectsList = addedObjectsList.Where( v => Utils.IsRecursiveChild( selectedObj.transform, v.instanceGameObject.transform ) );
            }
            var modifiedComponents = new List<Component>();
            if ( addComponents ) {
                addedComponentsList = PrefabUtility.GetAddedComponents( rootObj );
                addedComponentsList = addedComponentsList.Where( v => v.instanceComponent != null && Utils.IsRecursiveChild( selectedObj.transform, v.instanceComponent.transform ) );

                modifiedComponents.AddRange( addedComponentsList.Select( v => v.instanceComponent ) );
            }
#if UNITY_2022_1_OR_NEWER
            if ( removeGameObjects ) {
                removedObjectsList = PrefabUtility.GetRemovedGameObjects( rootObj );
                removedObjectsList = removedObjectsList.Where( v => Utils.IsRecursiveChild( selectedObj.transform, v.parentOfRemovedGameObjectInInstance.transform ) );
            }
#endif
            if ( removeComponents ) {
                removedComponentsList = PrefabUtility.GetRemovedComponents( rootObj );
                removedComponentsList = removedComponentsList.Where( v => Utils.IsRecursiveChild( selectedObj.transform, v.containingInstanceGameObject.transform ) );
                modifiedComponents.AddRange( removedComponentsList.Select( v => v.assetComponent ) );
            }
            if ( objectOverrides || componentOverrides ) {
                var list =  PrefabUtility.GetObjectOverrides( rootObj );
                if ( objectOverrides ) {
                    objectsOverridesList = list.Where( v => v.instanceObject is GameObject );
                    objectsOverridesList = objectsOverridesList.Where( v => Utils.IsRecursiveChild( selectedObj.transform, ( v.instanceObject as GameObject ).transform ) );
                }
                if ( componentOverrides ) {
                    componentsOverridesList = list.Where( v => v.instanceObject is Component );
                    componentsOverridesList = componentsOverridesList.Where( v => Utils.IsRecursiveChild( selectedObj.transform, ( v.instanceObject as Component ).transform ) );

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
    }
}
#endif