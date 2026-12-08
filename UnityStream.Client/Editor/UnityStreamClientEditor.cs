using UnityEditor;
using UnityEngine;

namespace UnityStream.Client.Editor
{
    [CustomEditor(typeof(UnityStreamClient))]
    public sealed class UnityStreamClientEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var client = (UnityStreamClient)target;
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("UNITYSTREAM · LIVE DIAGNOSTICS", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                EditorGUILayout.LabelField("Connection", client.ConnectionState.ToString());
                EditorGUILayout.LabelField("Viewers", client.ConnectedViewerCount.ToString());
                EditorGUILayout.LabelField("Active captures", client.ActiveCameraCount.ToString());

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reconnect"))
                        client.Reconnect();

                    if (GUILayout.Button("Copy Device ID"))
                        EditorGUIUtility.systemCopyBuffer = client.DeviceId ?? string.Empty;
                }

                if (GUILayout.Button("Test server connection"))
                    client.StartCoroutine(client.TestServerConnection((success, detail) =>
                    {
                        if (success) Debug.Log("[UnityStream] " + detail, client);
                        else Debug.LogWarning("[UnityStream] " + detail, client);
                    }));
            }

            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("Play mode muestra el estado de conexión, espectadores y capturas activas. El test de servidor y la reconexión están disponibles durante la ejecución.", MessageType.Info);
            else
                EditorGUILayout.HelpBox(client.GetDiagnosticsSummary(), MessageType.None);
        }
    }
}