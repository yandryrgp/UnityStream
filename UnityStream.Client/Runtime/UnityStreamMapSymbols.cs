using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Envía símbolos 2D configurados en Unity para dibujarlos sobre la vista Mapa.
    /// Los objetos 3D no se representan como modelos en el minimapa.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamMapSymbols : MonoBehaviour
    {
        [Serializable]
        private sealed class SymbolEntry
        {
            [Tooltip("Transform cuya posición aparecerá en el minimapa.")]
            public Transform target;
            [Tooltip("Sprite que se mostrará como símbolo.")]
            public Sprite icon;
            [Tooltip("Texto opcional debajo del símbolo.")]
            public string label;
            [Range(12, 64)] public int size = 28;
            public bool visible = true;
        }

        [Serializable]
        private sealed class EditorViewCommand
        {
            public string type;
            public bool topView;
        }

        [Serializable]
        private sealed class SymbolData
        {
            public float x;
            public float y;
            public int size;
            public string label;
            public string iconId;
        }

        [Serializable]
        private sealed class IconData
        {
            public string id;
            public string data;
        }

        [Serializable]
        private sealed class IconCatalog
        {
            public string type = "map.symbols.catalog";
            public IconData[] items;
        }

        [Serializable]
        private sealed class SymbolPacket
        {
            public string type = "map.symbols";
            public SymbolData[] items;
        }

        [Header("Conexión")]
        [SerializeField] private UnityStreamClient streamClient;

        [Header("Cámara y capas del minimapa")]
        [Tooltip("Capas que puede renderizar la cámara del mapa. Coloca el terreno en una capa propia, por ejemplo Ground, y excluye las capas de objetos.")]
        [SerializeField] private LayerMask mapBackgroundLayers = 1;
        [Tooltip("Nombre de la cámara cenital creada por UnityStreamRemoteSceneEditor.")]
        [SerializeField] private string topViewCameraName = "UnityStream - Vista de planta";

        [Header("Símbolos")]
        [SerializeField] private List<SymbolEntry> symbols = new List<SymbolEntry>();
        [SerializeField, Range(5f, 15f)] private float updatesPerSecond = 10f;

        private Camera _mapCamera;
        private readonly HashSet<string> _viewers = new HashSet<string>();
        private readonly Dictionary<Sprite, string> _iconCache = new Dictionary<Sprite, string>();
        private readonly HashSet<string> _catalogSentByViewer = new HashSet<string>();
        private float _elapsed;

        private void Start()
        {
            if (streamClient == null)
                streamClient = FindObjectOfType<UnityStreamClient>();

            var cameras = GetComponentsInChildren<Camera>(true);
            foreach (var candidate in cameras)
            {
                if (candidate != null && candidate.name == topViewCameraName)
                {
                    _mapCamera = candidate;
                    break;
                }
            }

            if (_mapCamera == null)
                Debug.LogError("[UnityStream MiniMapa] No se encontró la cámara cenital. Comprueba UnityStreamRemoteSceneEditor y el nombre configurado.");

            if (_mapCamera != null)
                _mapCamera.cullingMask = mapBackgroundLayers.value;

            if (streamClient == null)
            {
                Debug.LogError("[UnityStream MiniMapa] No se encontró UnityStreamClient.");
                return;
            }

            streamClient.ViewerConnected += OnViewerConnected;
            streamClient.RemoteControlChannelOpened += OnControlChannelOpened;
            streamClient.RemoteControlMessageReceived += OnRemoteControlMessage;
            streamClient.ViewerDisconnected += OnViewerDisconnected;
        }

        private void OnDestroy()
        {
            if (streamClient == null) return;
            streamClient.ViewerConnected -= OnViewerConnected;
            streamClient.RemoteControlChannelOpened -= OnControlChannelOpened;
            streamClient.RemoteControlMessageReceived -= OnRemoteControlMessage;
            streamClient.ViewerDisconnected -= OnViewerDisconnected;
        }

        private void OnViewerConnected(string viewerId)
        {
            if (!string.IsNullOrWhiteSpace(viewerId))
                _viewers.Add(viewerId);
        }

        private void OnControlChannelOpened(string viewerId)
        {
            if (!string.IsNullOrWhiteSpace(viewerId))
            {
                _viewers.Add(viewerId);
                SendIconCatalog(viewerId);
                SendSymbols(viewerId);
            }
        }

        private void OnRemoteControlMessage(string viewerId, string json)
        {
            if (_mapCamera == null || string.IsNullOrWhiteSpace(json)) return;
            EditorViewCommand command;
            try { command = JsonUtility.FromJson<EditorViewCommand>(json); }
            catch { return; }
            if (command == null || command.type != "editor.view") return;

            // En el Editor se muestran los modelos 3D; en el minimapa sólo las capas de fondo.
            _mapCamera.cullingMask = command.topView ? ~0 : mapBackgroundLayers.value;
        }

        private void OnViewerDisconnected(string viewerId)
        {
            _viewers.Remove(viewerId);
            _catalogSentByViewer.Remove(viewerId);
        }

        private void Update()
        {
            if (_mapCamera == null || streamClient == null || _viewers.Count == 0)
                return;

            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < 1f / Mathf.Clamp(updatesPerSecond, 5f, 15f))
                return;

            _elapsed = 0f;
            foreach (var viewerId in _viewers)
                SendSymbols(viewerId);
        }

        private void SendSymbols(string viewerId)
        {
            var items = new List<SymbolData>();
            foreach (var entry in symbols)
            {
                if (entry == null || !entry.visible || entry.target == null || entry.icon == null)
                    continue;

                var point = _mapCamera.WorldToViewportPoint(entry.target.position);
                if (point.z <= 0f || point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f)
                    continue;

                items.Add(new SymbolData
                {
                    x = point.x,
                    y = 1f - point.y,
                    size = Mathf.Clamp(entry.size, 12, 64),
                    label = entry.label ?? string.Empty,
                    iconId = entry.icon.name
                });
            }

            streamClient.SendRemoteControlMessage(viewerId,
                JsonUtility.ToJson(new SymbolPacket { items = items.ToArray() }));
        }

        private void SendIconCatalog(string viewerId)
        {
            if (_catalogSentByViewer.Contains(viewerId)) return;
            var catalog = new List<IconData>();
            foreach (var entry in symbols)
            {
                if (entry == null || !entry.visible || entry.icon == null) continue;
                var data = GetIconDataUrl(entry.icon);
                if (!string.IsNullOrEmpty(data) && !catalog.Exists(item => item.id == entry.icon.name))
                    catalog.Add(new IconData { id = entry.icon.name, data = data });
            }
            streamClient.SendRemoteControlMessage(viewerId,
                JsonUtility.ToJson(new IconCatalog { items = catalog.ToArray() }));
            _catalogSentByViewer.Add(viewerId);
        }

        private string GetIconDataUrl(Sprite sprite)
        {
            if (_iconCache.TryGetValue(sprite, out var cached))
                return cached;

            var texture = sprite.texture;
            if (texture == null || !texture.isReadable)
            {
                Debug.LogWarning("[UnityStream MiniMapa] El sprite '" + sprite.name +
                    "' no tiene Read/Write habilitado. Actívalo en la importación de su textura.");
                _iconCache[sprite] = string.Empty;
                return string.Empty;
            }

            try
            {
                var rect = sprite.textureRect;
                var width = Mathf.Clamp(Mathf.RoundToInt(rect.width), 1, 128);
                var height = Mathf.Clamp(Mathf.RoundToInt(rect.height), 1, 128);
                var cropped = new Texture2D(width, height, TextureFormat.RGBA32, false);
                cropped.SetPixels(texture.GetPixels(
                    Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y), width, height));
                cropped.Apply(false, false);
                var png = cropped.EncodeToPNG();
                Destroy(cropped);
                if (png == null || png.Length > 24 * 1024)
                {
                    Debug.LogWarning("[UnityStream MiniMapa] El sprite '" + sprite.name + "' supera el límite de 24 KB; reduce su resolución.");
                    _iconCache[sprite] = string.Empty;
                    return string.Empty;
                }
                var result = "data:image/png;base64," + Convert.ToBase64String(png);
                _iconCache[sprite] = result;
                return result;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UnityStream MiniMapa] No se pudo leer el sprite '" + sprite.name + "': " + exception.Message);
                _iconCache[sprite] = string.Empty;
                return string.Empty;
            }
        }
    }
}
