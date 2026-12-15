using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Publica posiciones y configuración del minimapa a cada visor mediante un canal WebRTC independiente.
    /// El mapa usa el plano X/Z de Unity y no depende de las cámaras auxiliares del editor.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamMiniMap : MonoBehaviour
    {
        public enum OrientationMode { NorthFixed, FollowReference }
        public enum TrackingMode { FollowReference, FixedCenter }

        [Serializable]
        private sealed class Marker
        {
            public string id;
            public string name;
            public string category;
            public string spriteId;
            public float x;
            public float z;
            public float rotation;
        }

        [Serializable]
        private sealed class SpriteAsset
        {
            public string id;
            public string dataUrl;
        }

        [Serializable]
        private sealed class Snapshot
        {
            public string type = "minimap.init";
            public int version = 1;
            public string orientation;
            public string tracking;
            public float centerX;
            public float centerZ;
            public float referenceRotation;
            public float minX;
            public float maxX;
            public float minZ;
            public float maxZ;
            public float zoom;
            public int width;
            public int height;
            public float updateRate;
            public Marker[] markers;
            public SpriteAsset[] sprites;
        }

        [Serializable]
        private sealed class UpdateMessage
        {
            public string type = "minimap.update";
            public int version = 1;
            public float centerX;
            public float centerZ;
            public float referenceRotation;
            public Marker[] markers;
            public SpriteAsset[] sprites;
        }

        [Header("Conexión")]
        [SerializeField] private UnityStreamClient streamClient;
        [SerializeField, Min(1f)] private float updatesPerSecond = 5f;

        [Header("Orientación y seguimiento")]
        [SerializeField] private OrientationMode orientation = OrientationMode.NorthFixed;
        [SerializeField] private TrackingMode tracking = TrackingMode.FollowReference;
        [SerializeField] private Transform reference;
        [SerializeField] private Vector2 fixedCenter;

        [Header("Área representada (coordenadas X/Z)")]
        [SerializeField] private Vector2 worldMin = new Vector2(-100f, -100f);
        [SerializeField] private Vector2 worldMax = new Vector2(100f, 100f);
        [SerializeField, Min(0.1f)] private float zoom = 1f;

        [Header("Apariencia")]
        [SerializeField, Range(120, 600)] private int width = 220;
        [SerializeField, Range(100, 500)] private int height = 180;
        [SerializeField] private bool showObjects = true;
        [SerializeField] private bool showWaypoints = true;
        [SerializeField] private bool showReference = true;
        [SerializeField] private UnityStreamMiniMapSpriteLibrary spriteLibrary;

        private static readonly HashSet<UnityStreamMiniMapElement> Elements = new HashSet<UnityStreamMiniMapElement>();
        private static readonly HashSet<UnityStreamMiniMapWaypoint> Waypoints = new HashSet<UnityStreamMiniMapWaypoint>();
        private readonly HashSet<string> _spriteIds = new HashSet<string>();
        private float _nextUpdate;

        private void OnEnable()
        {
            if (streamClient == null) streamClient = FindObjectOfType<UnityStreamClient>();
            if (streamClient != null) streamClient.MiniMapChannelOpened += OnMiniMapChannelOpened;
            _nextUpdate = 0f;
            if (streamClient != null)
                foreach (var viewerId in streamClient.GetConnectedViewerIds())
                    OnMiniMapChannelOpened(viewerId);
        }

        private void OnDisable()
        {
            if (streamClient != null) streamClient.MiniMapChannelOpened -= OnMiniMapChannelOpened;
        }

        private void Update()
        {
            if (streamClient == null || streamClient.ConnectedViewerCount == 0) return;
            if (Time.unscaledTime < _nextUpdate) return;
            _nextUpdate = Time.unscaledTime + 1f / Mathf.Clamp(updatesPerSecond, 1f, 20f);
            PublishUpdate();
        }

        private void OnMiniMapChannelOpened(string viewerId)
        {
            if (streamClient == null) return;
            _spriteIds.Clear();
            var snapshot = BuildSnapshot();
            streamClient.SendMiniMapMessage(viewerId, JsonUtility.ToJson(snapshot));
        }

        private void PublishUpdate()
        {
            var state = GetReferenceState();
            var message = new UpdateMessage
            {
                centerX = state.center.x,
                centerZ = state.center.y,
                referenceRotation = state.rotation,
                markers = BuildMarkers(true),
                sprites = BuildSpriteAssets()
            };
            var json = JsonUtility.ToJson(message);
            foreach (var viewerId in streamClient.GetConnectedViewerIds())
                streamClient.SendMiniMapMessage(viewerId, json);
        }

        private Snapshot BuildSnapshot()
        {
            var state = GetReferenceState();
            return new Snapshot
            {
                orientation = orientation == OrientationMode.NorthFixed ? "north" : "follow",
                tracking = tracking == TrackingMode.FollowReference ? "follow" : "fixed",
                centerX = state.center.x,
                centerZ = state.center.y,
                referenceRotation = state.rotation,
                minX = worldMin.x,
                maxX = Mathf.Max(worldMin.x + 0.01f, worldMax.x),
                minZ = worldMin.y,
                maxZ = Mathf.Max(worldMin.y + 0.01f, worldMax.y),
                zoom = Mathf.Clamp(zoom, 0.1f, 20f),
                width = width,
                height = height,
                updateRate = Mathf.Clamp(updatesPerSecond, 1f, 20f),
                markers = BuildMarkers(true),
                sprites = BuildSpriteAssets()
            };
        }

        private (Vector2 center, float rotation) GetReferenceState()
        {
            var center = tracking == TrackingMode.FollowReference && reference != null
                ? new Vector2(reference.position.x, reference.position.z)
                : fixedCenter;
            var rotation = reference != null ? reference.eulerAngles.y : 0f;
            return (center, rotation);
        }

        private Marker[] BuildMarkers(bool includeReference)
        {
            var result = new List<Marker>();
            if (includeReference && showReference && reference != null)
            {
                result.Add(new Marker
                {
                    id = "unitystream-reference",
                    name = reference.name,
                    category = "player",
                    spriteId = "player",
                    x = reference.position.x,
                    z = reference.position.z,
                    rotation = reference.eulerAngles.y
                });
            }

            if (showObjects)
                foreach (var item in Elements)
                    if (item != null && item.isActiveAndEnabled && item.Visible)
                        result.Add(new Marker
                        {
                            id = "object-" + item.ElementId,
                            name = item.DisplayName,
                            category = item.Category,
                            spriteId = ResolveSpriteId(item.MinimapSprite, item.Category),
                            x = item.transform.position.x,
                            z = item.transform.position.z,
                            rotation = item.transform.eulerAngles.y
                        });

            if (showWaypoints)
                foreach (var item in Waypoints)
                    if (item != null && item.isActiveAndEnabled && item.Visible)
                        result.Add(new Marker
                        {
                            id = "waypoint-" + item.WaypointId,
                            name = item.DisplayName,
                            category = "waypoint",
                            spriteId = ResolveSpriteId(item.MinimapSprite, "waypoint"),
                            x = item.transform.position.x,
                            z = item.transform.position.z,
                            rotation = item.transform.eulerAngles.y
                        });
            return result.ToArray();
        }

        private string ResolveSpriteId(Sprite sprite, string fallback)
        {
            if (sprite == null) return string.IsNullOrWhiteSpace(fallback) ? "object" : fallback;
            return "custom-" + sprite.name;
        }

        private SpriteAsset[] BuildSpriteAssets()
        {
            var assets = new List<SpriteAsset>();
            AddSprite(assets, "player", spriteLibrary != null ? spriteLibrary.GetSprite("player") : null);
            AddSprite(assets, "waypoint", spriteLibrary != null ? spriteLibrary.GetSprite("waypoint") : null);
            AddSprite(assets, "object", spriteLibrary != null ? spriteLibrary.GetSprite("object") : null);
            AddSprite(assets, "target", spriteLibrary != null ? spriteLibrary.GetSprite("target") : null);
            AddSprite(assets, "poi", spriteLibrary != null ? spriteLibrary.GetSprite("poi") : null);
            AddSprite(assets, "destination", spriteLibrary != null ? spriteLibrary.GetSprite("destination") : null);
            foreach (var item in Elements) if (item != null) AddSprite(assets, ResolveSpriteId(item.MinimapSprite, item.Category), item.MinimapSprite);
            foreach (var item in Waypoints) if (item != null) AddSprite(assets, ResolveSpriteId(item.MinimapSprite, "waypoint"), item.MinimapSprite);
            return assets.ToArray();
        }

        private void AddSprite(List<SpriteAsset> assets, string id, Sprite sprite)
        {
            if (sprite == null || string.IsNullOrWhiteSpace(id) || !_spriteIds.Add(id)) return;
            try
            {
                var texture = sprite.texture;
                var rect = sprite.textureRect;
                var pixels = texture.GetPixels((int)rect.x, (int)rect.y, (int)rect.width, (int)rect.height);
                var cropped = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false);
                cropped.SetPixels(pixels);
                cropped.Apply();
                var encoded = Convert.ToBase64String(cropped.EncodeToPNG());
                Destroy(cropped);
                assets.Add(new SpriteAsset { id = id, dataUrl = "data:image/png;base64," + encoded });
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream][MiniMapa] No se pudo serializar el sprite '" + sprite.name + "'. Comprueba que la textura sea legible. " + ex.Message);
            }
        }

        public static void Register(UnityStreamMiniMapElement element) { if (element != null) Elements.Add(element); }
        public static void Unregister(UnityStreamMiniMapElement element) { if (element != null) Elements.Remove(element); }
        public static void Register(UnityStreamMiniMapWaypoint waypoint) { if (waypoint != null) Waypoints.Add(waypoint); }
        public static void Unregister(UnityStreamMiniMapWaypoint waypoint) { if (waypoint != null) Waypoints.Remove(waypoint); }
    }
}
