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
        public enum DefaultSymbol
        {
            Player, Waypoint, Objective, Vehicle, Building, Camera, Danger, Spawn, Custom
        }

        [Serializable]
        private sealed class SymbolEntry
        {
            [Tooltip("Tipo de símbolo predeterminado. No necesitas importar sprites para usar estos iconos.")]
            public DefaultSymbol kind = DefaultSymbol.Waypoint;
            [Tooltip("Transform cuya posición aparecerá en el minimapa.")]
            public Transform target;
            [Tooltip("Sprite personalizado opcional. Si está vacío se utiliza el icono predeterminado del tipo.")]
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
        private readonly Dictionary<DefaultSymbol, Sprite> _defaultIcons = new Dictionary<DefaultSymbol, Sprite>();
        private float _elapsed;

        private void Start()
        {
            BuildDefaultIconSet();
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
                if (entry == null || !entry.visible || entry.target == null)
                    continue;

                var icon = ResolveIcon(entry);
                if (icon == null) continue;
                var point = _mapCamera.WorldToViewportPoint(entry.target.position);
                if (point.z <= 0f || point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f)
                    continue;

                items.Add(new SymbolData
                {
                    x = point.x,
                    y = 1f - point.y,
                    size = Mathf.Clamp(entry.size, 12, 64),
                    label = entry.label ?? string.Empty,
                    iconId = icon.name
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
                if (entry == null || !entry.visible) continue;
                var icon = ResolveIcon(entry);
                if (icon == null) continue;
                var data = GetIconDataUrl(icon);
                if (!string.IsNullOrEmpty(data) && !catalog.Exists(item => item.id == icon.name))
                    catalog.Add(new IconData { id = icon.name, data = data });
            }
            streamClient.SendRemoteControlMessage(viewerId,
                JsonUtility.ToJson(new IconCatalog { items = catalog.ToArray() }));
            _catalogSentByViewer.Add(viewerId);
        }


        private Sprite ResolveIcon(SymbolEntry entry)
        {
            if (entry.icon != null) return entry.icon;
            if (entry.kind == DefaultSymbol.Custom) return null;
            return _defaultIcons.TryGetValue(entry.kind, out var sprite) ? sprite : null;
        }

        // Genera iconos 2D ligeros en memoria para que el proyecto tenga un conjunto inicial sin importar archivos.
        private void BuildDefaultIconSet()
        {
            CreateDefaultIcon(DefaultSymbol.Player, new Color32(45, 145, 255, 255), 0);
            CreateDefaultIcon(DefaultSymbol.Waypoint, new Color32(40, 205, 135, 255), 1);
            CreateDefaultIcon(DefaultSymbol.Objective, new Color32(255, 190, 45, 255), 2);
            CreateDefaultIcon(DefaultSymbol.Vehicle, new Color32(35, 195, 220, 255), 3);
            CreateDefaultIcon(DefaultSymbol.Building, new Color32(155, 170, 190, 255), 4);
            CreateDefaultIcon(DefaultSymbol.Camera, new Color32(170, 105, 255, 255), 5);
            CreateDefaultIcon(DefaultSymbol.Danger, new Color32(245, 70, 75, 255), 6);
            CreateDefaultIcon(DefaultSymbol.Spawn, new Color32(90, 210, 100, 255), 7);
        }

        private void CreateDefaultIcon(DefaultSymbol kind, Color32 color, int shape)
        {
            const int resolution = 64;
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
            texture.name = "UnityStream_MapIcon_" + kind;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[resolution * resolution];
            var center = new Vector2(31.5f, 31.5f);
            Vector2[] polygon = null;
            if (shape == 2) polygon = new Vector2[] { new Vector2(32, 4), new Vector2(59, 55), new Vector2(5, 55) };
            else if (shape != 0 && shape != 1 && shape != 3 && shape != 4 && shape != 5 && shape != 7)
                polygon = new Vector2[] { new Vector2(32, 4), new Vector2(58, 19), new Vector2(58, 45), new Vector2(32, 60), new Vector2(6, 45), new Vector2(6, 19) };
            for (var y = 0; y < resolution; y++)
            for (var x = 0; x < resolution; x++)
            {
                var dx = x - center.x;
                var dy = y - center.y;
                var radius = Mathf.Sqrt(dx * dx + dy * dy);
                bool inside;
                if (shape == 0 || shape == 5) inside = radius <= 27f;
                else if (shape == 1) inside = Mathf.Abs(dx) + Mathf.Abs(dy) <= 27f;
                else if (shape == 2) inside = PointInPolygon(x, y, polygon);
                else if (shape == 3 || shape == 7) inside = Mathf.Abs(dx) <= 25f && Mathf.Abs(dy) <= 25f;
                else if (shape == 4) inside = Mathf.Abs(dx) <= 25f && Mathf.Abs(dy) <= 21f + Mathf.Abs(dx) * 0.15f;
                else inside = PointInPolygon(x, y, polygon);

                if (!inside) { pixels[y * resolution + x] = new Color32(0, 0, 0, 0); continue; }
                var edge = radius > 25f || (shape == 1 && Mathf.Abs(dx) + Mathf.Abs(dy) > 24f);
                pixels[y * resolution + x] = edge ? new Color32(12, 24, 40, 255) : color;
                if (radius < 9f && shape != 2)
                    pixels[y * resolution + x] = new Color32(255, 255, 255, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            var sprite = Sprite.Create(texture, new Rect(0, 0, resolution, resolution), new Vector2(0.5f, 0.5f), resolution);
            sprite.name = texture.name;
            _defaultIcons[kind] = sprite;
        }

        private bool PointInPolygon(float x, float y, Vector2[] polygon)
        {
            var inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if (((a.y > y) != (b.y > y)) &&
                    (x < (b.x - a.x) * (y - a.y) / (b.y - a.y + 0.0001f) + a.x))
                    inside = !inside;
            }
            return inside;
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
