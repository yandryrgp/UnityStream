using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    public sealed class UnityStreamManagerWindow : EditorWindow
    {
        private UnityStreamClient client;
        private Vector2 scroll;
        private int tab;

        [MenuItem("Tools/UnityStream/Panel de control")]
        public static void Open()
        {
            var window = GetWindow<UnityStreamManagerWindow>("UnityStream");
            window.minSize = new Vector2(420f, 520f);
            window.Show();
        }

        private void OnEnable()
        {
            if (Selection.activeGameObject != null)
                client = Selection.activeGameObject.GetComponent<UnityStreamClient>();
        }

        private void OnGUI()
        {
            DrawHeader();
            EditorGUILayout.Space(8);
            client = (UnityStreamClient)EditorGUILayout.ObjectField("Cliente activo", client, typeof(UnityStreamClient), true);
            if (client == null)
            {
                EditorGUILayout.HelpBox("Asigna un objeto con UnityStreamClient o selecciónalo en la jerarquía.", MessageType.Info);
                if (GUILayout.Button("Buscar en la escena")) FindClient();
                return;
            }

            tab = GUILayout.Toolbar(tab, new[] { "Resumen", "Cámaras", "Herramientas" });
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(10);
            switch (tab)
            {
                case 0: DrawOverview(); break;
                case 1: DrawCameras(); break;
                default: DrawTools(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawHeader()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("UNITYSTREAM", new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 });
                EditorGUILayout.LabelField("STUDIO · CLIENT CONFIGURATION", EditorStyles.miniLabel);
            }
        }

        private void DrawOverview()
        {
            var serialized = new SerializedObject(client);
            serialized.Update();
            var server = serialized.FindProperty("serverBaseUrl");
            var name = serialized.FindProperty("deviceNameOverride");
            var max = serialized.FindProperty("maxViewers");
            var profile = serialized.FindProperty("streamingProfile");
            var adaptive = serialized.FindProperty("adaptivePerformance");

            Section("CONEXIÓN");
            EditorGUILayout.PropertyField(server, new GUIContent("Servidor URL"));
            EditorGUILayout.PropertyField(name, new GUIContent("Nombre del emisor"));
            Section("STREAMING");
            EditorGUILayout.PropertyField(max, new GUIContent("Máximo de espectadores"));
            EditorGUILayout.PropertyField(profile, new GUIContent("Perfil de calidad"));
            EditorGUILayout.PropertyField(adaptive, new GUIContent("Rendimiento adaptativo"));
            serialized.ApplyModifiedProperties();

            Section("ESTADO EN TIEMPO REAL");
            using (new EditorGUILayout.HorizontalScope())
            {
                Stat("Conexión", client.ConnectionState.ToString());
                Stat("Espectadores", client.ConnectedViewerCount.ToString());
                Stat("Capturas", client.ActiveCameraCount.ToString());
            }
            if (Application.isPlaying)
                EditorGUILayout.HelpBox(client.GetDiagnosticsSummary(), MessageType.None);
            else
                EditorGUILayout.HelpBox("Entra en Play para ver el estado de red y las métricas en tiempo real.", MessageType.Info);
        }

        private void DrawCameras()
        {
            var serialized = new SerializedObject(client);
            serialized.Update();
            var cameras = serialized.FindProperty("availableCameras");
            var defaultCamera = serialized.FindProperty("defaultCamera");
            var topViewCamera = serialized.FindProperty("secondaryTopViewCamera").objectReferenceValue as Camera;
            var previewCamera = serialized.FindProperty("secondaryPreviewCamera").objectReferenceValue as Camera;
            var recordingCamera = serialized.FindProperty("secondaryRecordingCamera");

            Section("FUENTES DE VÍDEO");
            EditorGUILayout.HelpBox("Registra cámaras dedicadas con UnityStreamCaptureCamera. No agregues la cámara principal del juego. Las cámaras de captura permanecen deshabilitadas cuando no están transmitiendo.", MessageType.Info);
            EditorGUILayout.PropertyField(defaultCamera, new GUIContent("Cámara predeterminada"));
            EditorGUILayout.PropertyField(recordingCamera, new GUIContent("Cámara hija de grabación"));
            EditorGUILayout.HelpBox("Asigna aquí una cámara hija de la principal con UnityStreamCaptureCamera. Esta fuente se usa exclusivamente para grabar.", MessageType.None);
            using (new EditorGUI.DisabledScope(defaultCamera.objectReferenceValue == null))
            {
                if (GUILayout.Button(recordingCamera.objectReferenceValue == null ? "Crear cámara hija de grabación" : "Recrear cámara hija de grabación"))
                    CreateRecordingCamera(defaultCamera.objectReferenceValue as Camera, recordingCamera, serialized);
            }
            EditorGUILayout.PropertyField(cameras, new GUIContent("Cámaras disponibles"), true);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Detectar escena")) AddCameras(cameras,
                    Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None), topViewCamera, previewCamera);
                if (GUILayout.Button("Agregar selección")) AddSelected(cameras, topViewCamera, previewCamera);
            }

            EditorGUILayout.LabelField("Total registradas", cameras.arraySize.ToString());
            serialized.ApplyModifiedProperties();

            EditorGUILayout.Space(10);
            Section("PREFABS DE CÁMARA");
            EditorGUILayout.HelpBox("Genera plantillas reutilizables dentro de Assets/UnityStream/Prefabs.", MessageType.None);
            if (GUILayout.Button("Crear prefabs estándar", GUILayout.Height(32)))
                UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
            EditorGUILayout.LabelField("• Cámara principal", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("• Cámara secundaria", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("• Rig de cuatro cámaras", EditorStyles.miniLabel);
        }

        private static void CreateRecordingCamera(Camera parentCamera, SerializedProperty recordingCameraProperty, SerializedObject serialized)
        {
            if (parentCamera == null) return;
            if (recordingCameraProperty.objectReferenceValue != null &&
                !EditorUtility.DisplayDialog("UnityStream", "¿Reemplazar la cámara hija de grabación asignada?", "Reemplazar", "Cancelar"))
                return;
            var go = new GameObject("UnityStream_RecordingCamera");
            Undo.RegisterCreatedObjectUndo(go, "Crear cámara hija de grabación");
            go.transform.SetParent(parentCamera.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var camera = go.AddComponent<Camera>();
            EditorUtility.CopySerialized(parentCamera, camera);
            camera.enabled = false;
            camera.targetTexture = null;
            camera.tag = "Untagged";
            go.AddComponent<UnityStreamCaptureCamera>();
            recordingCameraProperty.objectReferenceValue = camera;
            serialized.ApplyModifiedProperties();
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            Debug.Log("[UnityStream] Cámara hija de grabación creada bajo " + parentCamera.name + ".", go);
        }

        private void DrawTools()
        {
            Section("ACCIONES RÁPIDAS");
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button("Reconectar al servidor")) client.Reconnect();
                if (GUILayout.Button("Probar conexión HTTP"))
                    client.StartCoroutine(client.TestServerConnection((ok, detail) =>
                    {
                        if (ok) Debug.Log("[UnityStream] " + detail, client);
                        else Debug.LogWarning("[UnityStream] " + detail, client);
                    }));
            }
            if (GUILayout.Button("Copiar ID del dispositivo"))
                EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
            if (GUILayout.Button("Seleccionar objeto en jerarquía"))
                Selection.activeObject = client.gameObject;
            if (GUILayout.Button("Crear prefabs de cámara"))
                UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("Reconexión y prueba de servidor disponibles durante Play.", MessageType.Info);
        }

        private static void AddSelected(SerializedProperty list, Camera topViewCamera, Camera previewCamera)
        {
            var selected = new List<Camera>();
            foreach (var go in Selection.gameObjects)
                selected.AddRange(go.GetComponentsInChildren<Camera>(true));
            AddCameras(list, selected, topViewCamera, previewCamera);
        }

        private static void AddCameras(SerializedProperty list, IEnumerable<Camera> source, Camera topViewCamera, Camera previewCamera)
        {
            var added = 0;
            var skipped = 0;
            foreach (var camera in source)
            {
                if (camera == null) continue;
                if (camera == topViewCamera || camera == previewCamera ||
                    camera.GetComponent<UnityStreamCaptureCamera>() == null ||
                    camera.CompareTag("MainCamera") || camera.GetComponent<AudioListener>() != null)
                {
                    skipped++;
                    continue;
                }
                var exists = false;
                for (var i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == camera) { exists = true; break; }
                if (exists) continue;
                var index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                list.GetArrayElementAtIndex(index).objectReferenceValue = camera;
                added++;
            }
            if (added > 0) Debug.Log("[UnityStream] Se agregaron " + added + " cámaras exclusivas de captura.");
            if (skipped > 0) Debug.LogWarning("[UnityStream] Se omitieron " + skipped + " cámaras: deben tener UnityStreamCaptureCamera, no usar el tag MainCamera y no incluir AudioListener.");
        }

        private void FindClient()
        {
            client = Object.FindFirstObjectByType<UnityStreamClient>();
            if (client != null) EditorGUIUtility.PingObject(client);
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
        }

        private static void Stat(string label, string value)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
                EditorGUILayout.LabelField(value, EditorStyles.boldLabel);
            }
        }
    }
}