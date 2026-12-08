using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    [CustomEditor(typeof(UnityStreamClient))]
    public sealed class UnityStreamClientEditor : UnityEditor.Editor
    {
        private static void AddCameras(SerializedProperty cameraList, IEnumerable<Camera> cameras)
        {
            if (cameraList == null || cameras == null) return;
            var added = 0;
            foreach (var camera in cameras)
            {
                if (camera == null) continue;
                var exists = false;
                for (var i = 0; i < cameraList.arraySize; i++)
                    if (cameraList.GetArrayElementAtIndex(i).objectReferenceValue == camera)
                    {
                        exists = true;
                        break;
                    }

                if (exists) continue;
                var index = cameraList.arraySize;
                cameraList.InsertArrayElementAtIndex(index);
                cameraList.GetArrayElementAtIndex(index).objectReferenceValue = camera;
                added++;
            }

            if (added > 0)
                Debug.Log("[UnityStream] Se agregaron " + added + " cámara(s) al Inspector.");
            else
                Debug.Log("[UnityStream] No se agregaron cámaras: no hay cámaras nuevas en la selección.");
        }

        public override void OnInspectorGUI()
        {
            if (Application.isPlaying) Repaint();
            serializedObject.Update();
            DrawDefaultInspector();

            var cameraList = serializedObject.FindProperty("availableCameras");
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("GESTIÓN DE CÁMARAS", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Selecciona cámaras en la jerarquía y pulsa Agregar, o detecta automáticamente todas las cámaras de esta escena. Se registran en Available Cameras y quedan disponibles para los visores.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Agregar cámaras seleccionadas"))
                {
                    var selected = new List<Camera>();
                    foreach (var gameObject in Selection.gameObjects)
                        selected.AddRange(gameObject.GetComponentsInChildren<Camera>(true));
                    AddCameras(cameraList, selected);
                }

                if (GUILayout.Button("Detectar cámaras de escena"))
                {
                    AddCameras(cameraList, Object.FindObjectsByType<Camera>(
                        FindObjectsInactive.Include, FindObjectsSortMode.None));
                }
            }

            EditorGUILayout.LabelField("Cámaras registradas", cameraList.arraySize.ToString());
            if (GUILayout.Button("Limpiar lista de cámaras"))
            {
                if (EditorUtility.DisplayDialog("UnityStream", "¿Quitar todas las cámaras registradas? Debes asignar al menos una antes de iniciar el streaming.", "Quitar todas", "Cancelar"))
                    cameraList.ClearArray();
            }

            serializedObject.ApplyModifiedProperties();

            var client = (UnityStreamClient)target;
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("UNITYSTREAM · DIAGNÓSTICO EN VIVO", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                EditorGUILayout.LabelField("Conexión", client.ConnectionState.ToString());
                EditorGUILayout.LabelField("Espectadores", client.ConnectedViewerCount.ToString());
                EditorGUILayout.LabelField("Capturas activas", client.ActiveCameraCount.ToString());

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reconectar"))
                        client.Reconnect();

                    if (GUILayout.Button("Copiar ID del dispositivo"))
                        EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
                }

                if (GUILayout.Button("Probar conexión con el servidor"))
                    client.StartCoroutine(client.TestServerConnection((success, detail) =>
                    {
                        if (success) Debug.Log("[UnityStream] " + detail, client);
                        else Debug.LogWarning("[UnityStream] " + detail, client);
                    }));
            }

            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("El modo Play muestra conexión, espectadores y capturas activas. La prueba del servidor y la reconexión están disponibles durante la ejecución.", MessageType.Info);
            else
                EditorGUILayout.HelpBox(client.GetDiagnosticsSummary(), MessageType.None);
        }
    }
}