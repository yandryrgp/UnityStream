// Generador de objetos y recursos de cámara utilizados por las herramientas del editor.
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    internal static class UnityStreamCameraPrefabFactory
    {
        private const string PrefabFolder = "Assets/UnityStream/Prefabs";

        public static void CreateStandardPrefabs()
        {
            var mainPath = PrefabFolder + "/UnityStream_CaptureCamera.prefab";
            var secondaryPath = PrefabFolder + "/UnityStream_SecondaryCaptureCamera.prefab";
            var rigPath = PrefabFolder + "/UnityStream_FourCameraCaptureRig.prefab";
            var hasExisting = AssetDatabase.LoadAssetAtPath<GameObject>(mainPath) != null ||
                              AssetDatabase.LoadAssetAtPath<GameObject>(secondaryPath) != null ||
                              AssetDatabase.LoadAssetAtPath<GameObject>(rigPath) != null;
            if (hasExisting && !EditorUtility.DisplayDialog("UnityStream",
                    "Ya existen uno o más prefabs estándar. ¿Deseas reemplazarlos?",
                    "Reemplazar", "Cancelar"))
                return;

            EnsureFolder("Assets/UnityStream");
            EnsureFolder(PrefabFolder);

            CreateCameraPrefab("UnityStream_CaptureCamera", 0f, 60f);
            CreateCameraPrefab("UnityStream_SecondaryCaptureCamera", 1f, 60f);
            CreateCameraRigPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("UnityStream", "Se crearon los prefabs de cámara en:\n" + PrefabFolder, "Aceptar");
            var createdPrefab = AssetDatabase.LoadAssetAtPath<Object>(mainPath);
            if (createdPrefab != null) EditorGUIUtility.PingObject(createdPrefab);
        }

        private static void CreateCameraPrefab(string assetName, float depth, float fieldOfView)
        {
            var path = PrefabFolder + "/" + assetName + ".prefab";
            var root = new GameObject(assetName);
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.depth = depth;
                camera.fieldOfView = fieldOfView;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 1000f;
                camera.enabled = false;
                root.AddComponent<UnityStreamCaptureCamera>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void CreateCameraRigPrefab()
        {
            const string assetName = "UnityStream_FourCameraRig";
            var root = new GameObject(assetName);
            try
            {
                var positions = new[]
                {
                    new Vector3(0f, 1.6f, -4f),
                    new Vector3(4f, 1.6f, 0f),
                    new Vector3(0f, 1.6f, 4f),
                    new Vector3(-4f, 1.6f, 0f)
                };
                var yaws = new[] { 0f, 90f, 180f, 270f };
                for (var i = 0; i < positions.Length; i++)
                {
                    var cameraObject = new GameObject("Camera " + (i + 1));
                    cameraObject.transform.SetParent(root.transform, false);
                    cameraObject.transform.localPosition = positions[i];
                    cameraObject.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
                    var camera = cameraObject.AddComponent<Camera>();
                    camera.fieldOfView = 60f;
                    camera.nearClipPlane = 0.1f;
                    camera.farClipPlane = 1000f;
                    camera.depth = i;
                    camera.enabled = false;
                    cameraObject.AddComponent<UnityStreamCaptureCamera>();
                }
                PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + assetName + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            var folder = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }
    }

}