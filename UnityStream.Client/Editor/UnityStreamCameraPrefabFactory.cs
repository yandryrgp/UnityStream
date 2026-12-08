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
            EnsureFolder("Assets/UnityStream");
            EnsureFolder(PrefabFolder);

            CreateCameraPrefab("UnityStream_MainCamera", "MainCamera", 0f, 60f,
                "Cámara principal recomendada para el primer espectador.");
            CreateCameraPrefab("UnityStream_SecondaryCamera", "Untagged", 1f, 60f,
                "Cámara secundaria seleccionable por cada espectador.");
            CreateCameraRigPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("UnityStream", "Se crearon los prefabs de cámara en:\n" + PrefabFolder, "Aceptar");
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(PrefabFolder));
        }

        private static void CreateCameraPrefab(string assetName, string tag, float depth, float fieldOfView, string description)
        {
            var path = PrefabFolder + "/" + assetName + ".prefab";
            var root = new GameObject(assetName);
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.tag = tag;
                camera.depth = depth;
                camera.fieldOfView = fieldOfView;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 1000f;
                camera.enabled = true;
                var marker = root.AddComponent<UnityStreamCameraPreset>();
                marker.Description = description;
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
                    cameraObject.AddComponent<UnityStreamCameraPreset>().Description =
                        "Vista " + (i + 1) + " del rig de cuatro cámaras. Ajusta posición y rotación a tu escena.";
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

    /// <summary>Editor metadata for generated camera templates; it has no runtime streaming behavior.</summary>
    public sealed class UnityStreamCameraPreset : MonoBehaviour
    {
        [SerializeField, TextArea] private string description;
        public string Description { get => description; set => description = value; }
    }
}