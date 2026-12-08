using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    [CustomEditor(typeof(UnityStreamClient))]
    public sealed class UnityStreamClientEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (Application.isPlaying) Repaint();
            DrawDefaultInspector();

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