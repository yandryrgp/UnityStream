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
            DrawPropertiesExcluding(serializedObject, "m_Script", "availableCameras", "defaultCamera", "cameraConfigurations");
            DrawCameraManagement();
            serializedObject.ApplyModifiedProperties();
            DrawRuntimeStatus();
        }

        private static void DrawHeader()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("UNITYSTREAM CLIENT", new GUIStyle(EditorStyles.boldLabel) { fontSize = 16 });
                EditorGUILayout.LabelField("LAN VIDEO PUBLISHER · UNITY 6", EditorStyles.miniLabel);
            }
        }

        private void DrawCameraManagement()
        {
            var cameras = serializedObject.FindProperty("availableCameras");
            var defaultCamera = serializedObject.FindProperty("defaultCamera");
            var configurations = serializedObject.FindProperty("cameraConfigurations");
            var topViewCamera = serializedObject.FindProperty("secondaryTopViewCamera").objectReferenceValue as Camera;
            var previewCamera = serializedObject.FindProperty("secondaryPreviewCamera").objectReferenceValue as Camera;
            var recordingCamera = serializedObject.FindProperty("secondaryRecordingCamera");

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("CÁMARAS EXCLUSIVAS DE TRANSMISIÓN", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Usa únicamente cámaras con UnityStreamCaptureCamera. No registres la cámara del jugador ni la MainCamera: UnityStream las mantiene separadas y deshabilita las cámaras de captura cuando no se están transmitiendo.", MessageType.Info);
            EditorGUILayout.PropertyField(defaultCamera, new GUIContent("Cámara predeterminada"));
            EditorGUILayout.PropertyField(recordingCamera, new GUIContent("Cámara hija de grabación"));
            EditorGUILayout.HelpBox("La cámara de grabación debe ser hija de la cámara principal, tener UnityStreamCaptureCamera y no llevar el tag MainCamera ni AudioListener. Se activa únicamente mientras grabas.", MessageType.None);
            using (new EditorGUI.DisabledScope(defaultCamera.objectReferenceValue == null))
            {
                if (GUILayout.Button(recordingCamera.objectReferenceValue == null ? "Crear cámara hija de grabación" : "Recrear cámara hija de grabación"))
                    CreateRecordingCamera(defaultCamera.objectReferenceValue as Camera, recordingCamera);
            }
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
                if (GUILayout.Button("Agregar selección"))
                {
                    var selected = new List<Camera>();
                    foreach (var go in Selection.gameObjects)
                        selected.AddRange(go.GetComponentsInChildren<Camera>(true));
                    AddCameras(cameras, selected, topViewCamera, previewCamera);
                }
                if (GUILayout.Button("Detectar escena"))
                    AddCameras(cameras, Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None), topViewCamera, previewCamera);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Crear prefabs"))
                    UnityStreamCameraPrefabFactory.CreateStandardPrefabs();
                if (GUILayout.Button("Abrir panel"))
                    UnityStreamManagerWindow.Open();
            }
            if (GUILayout.Button("Limpiar lista"))
            {
                if (EditorUtility.DisplayDialog("UnityStream", "¿Quitar todas las cámaras registradas?", "Quitar", "Cancelar"))
                {
                    cameras.ClearArray();
                    configurations.ClearArray();
                    defaultCamera.objectReferenceValue = null;
                }
            }
        }

        private void CreateRecordingCamera(Camera parentCamera, SerializedProperty recordingCameraProperty)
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
            if (camera.GetComponent<AudioListener>() != null)
                Undo.DestroyObjectImmediate(camera.GetComponent<AudioListener>());
            go.AddComponent<UnityStreamCaptureCamera>();

            recordingCameraProperty.objectReferenceValue = camera;
            serializedObject.ApplyModifiedProperties();
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            Debug.Log("[UnityStream] Cámara hija de grabación creada bajo " + parentCamera.name + ".", go);
        }

        private void DrawRuntimeStatus()
        {
            var client = (UnityStreamClient)target;
            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("ESTADO DEL EMISOR", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Conexión", client.ConnectionState.ToString());
                    EditorGUILayout.LabelField("Espectadores", client.ConnectedViewerCount.ToString());
                    EditorGUILayout.LabelField("Capturas", client.ActiveCameraCount.ToString());
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reconectar")) client.Reconnect();
                    if (GUILayout.Button("Copiar ID")) EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
                }
                if (GUILayout.Button("Probar servidor"))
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