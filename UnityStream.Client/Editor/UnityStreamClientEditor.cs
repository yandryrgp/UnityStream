// Inspector personalizado del componente cliente: organiza los parámetros de conexión y captura.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    [CustomEditor(typeof(UnityStreamClient))]
    public sealed class UnityStreamClientEditor : UnityEditor.Editor
    {
        private bool showCameraDetails = true;

        public override void OnInspectorGUI()
        {
            if (Application.isPlaying) Repaint();
            serializedObject.Update();
            DrawHeader();
            UnityStreamEditorUI.Section("Configuración general", "Conexión, captura y comportamiento del emisor.");
            UnityStreamEditorUI.BeginCard();
            DrawPropertiesExcluding(serializedObject, "m_Script", "availableCameras", "defaultCamera", "cameraConfigurations");
            UnityStreamEditorUI.EndCard();
            DrawCameraManagement();
            serializedObject.ApplyModifiedProperties();
            DrawRuntimeStatus();
        }

        private static void DrawHeader()
        {
            UnityStreamEditorUI.Header("Emisor de vídeo · Unity 6");
        }

        private void DrawCameraManagement()
        {
            var cameras = serializedObject.FindProperty("availableCameras");
            var defaultCamera = serializedObject.FindProperty("defaultCamera");
            var configurations = serializedObject.FindProperty("cameraConfigurations");
            var topViewCamera = serializedObject.FindProperty("secondaryTopViewCamera").objectReferenceValue as Camera;
            var previewCamera = serializedObject.FindProperty("secondaryPreviewCamera").objectReferenceValue as Camera;

            UnityStreamEditorUI.Section("Cámaras de transmisión", "Fuentes dedicadas para emitir vídeo sin interferir con la cámara principal del juego.");
            UnityStreamEditorUI.BeginCard();
            EditorGUILayout.HelpBox("Usa únicamente cámaras con UnityStreamCaptureCamera. No registres la cámara del jugador ni la MainCamera: UnityStream las mantiene separadas y deshabilita las cámaras de captura cuando no se están transmitiendo.", MessageType.Info);
            EditorGUILayout.PropertyField(defaultCamera, new GUIContent("Cámara predeterminada"));
            showCameraDetails = EditorGUILayout.Foldout(showCameraDetails, "Cámaras disponibles (" + cameras.arraySize + ")", true);
            if (showCameraDetails)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(cameras, GUIContent.none, true);
                EditorGUILayout.PropertyField(configurations, new GUIContent("Configuración por cámara"), true);
                EditorGUI.indentLevel--;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (UnityStreamEditorUI.Button("＋ Agregar selección", true))
                {
                    var selected = new List<Camera>();
                    foreach (var go in Selection.gameObjects)
                        selected.AddRange(go.GetComponentsInChildren<Camera>(true));
                    AddCameras(cameras, selected, topViewCamera, previewCamera);
                }
                if (UnityStreamEditorUI.Button("⌕ Detectar escena"))
                    AddCameras(cameras, Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None), topViewCamera, previewCamera);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (UnityStreamEditorUI.Button("＋ Crear prefabs"))
                    UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
                if (UnityStreamEditorUI.Button("▦ Abrir panel"))
                    UnityStreamManagerWindow.Open();
            }
            if (UnityStreamEditorUI.Button("Limpiar lista"))
            {
                if (EditorUtility.DisplayDialog("UnityStream", "¿Quitar todas las cámaras registradas?", "Quitar", "Cancelar"))
                {
                    cameras.ClearArray();
                    configurations.ClearArray();
                    defaultCamera.objectReferenceValue = null;
                }
            }
            UnityStreamEditorUI.EndCard();
        }

        private void DrawRuntimeStatus()
        {
            var client = (UnityStreamClient)target;
            UnityStreamEditorUI.Section("Estado del emisor", "Indicadores disponibles durante la ejecución.");
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    UnityStreamEditorUI.Stat("Conexión", client.ConnectionState.ToString());
                    UnityStreamEditorUI.Stat("Espectadores", client.ConnectedViewerCount.ToString());
                    UnityStreamEditorUI.Stat("Cámaras activas", client.ActiveCameraCount.ToString());
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (UnityStreamEditorUI.Button("↻ Reconectar", true)) client.Reconnect();
                    if (UnityStreamEditorUI.Button("▣ Copiar ID")) EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
                }
                if (UnityStreamEditorUI.Button("⌁ Probar servidor"))
                    client.StartCoroutine(client.TestServerConnection((ok, detail) =>
                    {
                        if (ok) Debug.Log("[UnityStream] " + detail, client);
                        else Debug.LogWarning("[UnityStream] " + detail, client);
                    }));
            }
            if (Application.isPlaying)
                EditorGUILayout.HelpBox(client.GetDiagnosticsSummary(), MessageType.None);
            else
                EditorGUILayout.HelpBox("Abre Tools > UnityStream > Panel de control para administrar el cliente y generar prefabs. Las métricas aparecen durante Play.", MessageType.Info);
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
    }
}