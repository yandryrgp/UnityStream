// Ventana de administración de UnityStream: facilita la configuración desde el editor de Unity.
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
            UnityStreamEditorUI.BeginCard();
            client = (UnityStreamClient)EditorGUILayout.ObjectField("Cliente activo", client, typeof(UnityStreamClient), true);
            UnityStreamEditorUI.EndCard();
            if (client == null)
            {
                EditorGUILayout.HelpBox("Asigna un objeto con UnityStreamClient o selecciónalo en la jerarquía.", MessageType.Info);
                if (UnityStreamEditorUI.Button("⌕ Buscar en la escena", true)) FindClient();
                return;
            }

            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.95f, 0.52f, 0.19f);
            tab = GUILayout.Toolbar(tab, new[] { "Resumen", "Cámaras", "Herramientas" });
            GUI.backgroundColor = previous;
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
            UnityStreamEditorUI.Header("Studio · configuración del cliente");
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

            Section("Conexión");
            UnityStreamEditorUI.BeginCard();
            EditorGUILayout.PropertyField(server, new GUIContent("Servidor URL"));
            EditorGUILayout.PropertyField(name, new GUIContent("Nombre del emisor"));
            UnityStreamEditorUI.EndCard();
            Section("Streaming");
            UnityStreamEditorUI.BeginCard();
            EditorGUILayout.PropertyField(max, new GUIContent("Máximo de espectadores"));
            EditorGUILayout.PropertyField(profile, new GUIContent("Perfil de calidad"));
            EditorGUILayout.PropertyField(adaptive, new GUIContent("Rendimiento adaptativo"));
            UnityStreamEditorUI.EndCard();
            serialized.ApplyModifiedProperties();

            Section("Estado en tiempo real");
            using (new EditorGUILayout.HorizontalScope())
            {
                UnityStreamEditorUI.Stat("Conexión", client.ConnectionState.ToString());
                UnityStreamEditorUI.Stat("Espectadores", client.ConnectedViewerCount.ToString());
                UnityStreamEditorUI.Stat("Cámaras activas", client.ActiveCameraCount.ToString());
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

            Section("Fuentes de vídeo");
            UnityStreamEditorUI.BeginCard();
            EditorGUILayout.HelpBox("Registra cámaras dedicadas con UnityStreamCaptureCamera. No agregues la cámara principal del juego. Las cámaras de captura permanecen deshabilitadas cuando no están transmitiendo.", MessageType.Info);
            EditorGUILayout.PropertyField(defaultCamera, new GUIContent("Cámara predeterminada"));
            EditorGUILayout.PropertyField(cameras, new GUIContent("Cámaras disponibles"), true);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (UnityStreamEditorUI.Button("⌕ Detectar escena", true)) AddCameras(cameras,
                    Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None), topViewCamera, previewCamera);
                if (UnityStreamEditorUI.Button("＋ Agregar selección")) AddSelected(cameras, topViewCamera, previewCamera);
            }

            EditorGUILayout.LabelField("Total registradas", cameras.arraySize.ToString());
            serialized.ApplyModifiedProperties();
            UnityStreamEditorUI.EndCard();

            EditorGUILayout.Space(10);
            Section("Prefabs de cámara");
            EditorGUILayout.HelpBox("Genera plantillas reutilizables dentro de Assets/UnityStream/Prefabs.", MessageType.None);
            if (UnityStreamEditorUI.Button("＋ Crear prefabs estándar", true, GUILayout.Height(32)))
                UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
            EditorGUILayout.LabelField("• Cámara principal", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("• Cámara secundaria", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("• Rig de cuatro cámaras", EditorStyles.miniLabel);
        }

        private void DrawTools()
        {
            Section("Acciones rápidas");
            UnityStreamEditorUI.BeginCard();
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (UnityStreamEditorUI.Button("↻ Reconectar al servidor", true)) client.Reconnect();
                if (UnityStreamEditorUI.Button("⌁ Probar conexión HTTP"))
                    client.StartCoroutine(client.TestServerConnection((ok, detail) =>
                    {
                        if (ok) Debug.Log("[UnityStream] " + detail, client);
                        else Debug.LogWarning("[UnityStream] " + detail, client);
                    }));
            }
            if (UnityStreamEditorUI.Button("▣ Copiar ID del dispositivo"))
                EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
            if (UnityStreamEditorUI.Button("◎ Seleccionar objeto en jerarquía"))
                Selection.activeObject = client.gameObject;
            if (UnityStreamEditorUI.Button("＋ Crear prefabs de cámara"))
                UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("Reconexión y prueba de servidor disponibles durante Play.", MessageType.Info);
            UnityStreamEditorUI.EndCard();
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
            UnityStreamEditorUI.Section(title);
        }

        private static void Stat(string label, string value)
        {
            UnityStreamEditorUI.Stat(label, value);
        }
    }
}