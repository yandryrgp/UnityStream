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
            public TerrainAsset[] terrains;
        }

        [Serializable]
        private sealed class TerrainAsset
        {
            public string id;
            public float minX;
            public float maxX;
            public float minZ;
            public float maxZ;
            public string dataUrl;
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
        [SerializeField] private bool autoDiscoverSceneRenderers = true;
        [SerializeField, Min(0.25f)] private float discoveryInterval = 1f;
        [SerializeField, Range(32, 256)] private int terrainTextureResolution = 128;
        [SerializeField] private bool useTerrainBounds = true;

        private static readonly HashSet<UnityStreamMiniMapElement> Elements = new HashSet<UnityStreamMiniMapElement>();
        private static readonly HashSet<UnityStreamMiniMapWaypoint> Waypoints = new HashSet<UnityStreamMiniMapWaypoint>();
        private readonly HashSet<string> _spriteIds = new HashSet<string>();
        private float _nextUpdate;
        private float _nextDiscovery;

        private void OnEnable()
        {
            if (streamClient == null) streamClient = FindObjectOfType<UnityStreamClient>();
            if (streamClient != null) streamClient.MiniMapChannelOpened += OnMiniMapChannelOpened;
            _nextUpdate = 0f;
            _nextDiscovery = 0f;
            DiscoverSceneObjects();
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
            if (autoDiscoverSceneRenderers && Time.unscaledTime >= _nextDiscovery)
            {
                _nextDiscovery = Time.unscaledTime + Mathf.Max(0.25f, discoveryInterval);
                DiscoverSceneObjects();
            }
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
                sprites = BuildSpriteAssets(),
                terrains = BuildTerrainAssets()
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
                minX = GetWorldMin().x,
                maxX = Mathf.Max(GetWorldMin().x + 0.01f, GetWorldMax().x),
                minZ = GetWorldMin().y,
                maxZ = Mathf.Max(GetWorldMin().y + 0.01f, GetWorldMax().y),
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
                : tracking == TrackingMode.FixedCenter ? fixedCenter : GetTerrainCenter();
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
            AddSprite(assets, "player", GetSprite("player"));
            AddSprite(assets, "waypoint", GetSprite("waypoint"));
            AddSprite(assets, "object", GetSprite("object"));
            AddSprite(assets, "target", GetSprite("target"));
            AddSprite(assets, "poi", GetSprite("poi"));
            AddSprite(assets, "destination", GetSprite("destination"));
            AddSprite(assets, "vehicle", GetSprite("vehicle"));
            AddSprite(assets, "building", GetSprite("building"));
            AddSprite(assets, "enemy", GetSprite("enemy"));
            AddSprite(assets, "ally", GetSprite("ally"));
            AddSprite(assets, "camera", GetSprite("camera"));
            AddSprite(assets, "spawn", GetSprite("spawn"));
            foreach (var item in Elements) if (item != null) AddSprite(assets, ResolveSpriteId(item.MinimapSprite, item.Category), item.MinimapSprite);
            foreach (var item in Waypoints) if (item != null) AddSprite(assets, ResolveSpriteId(item.MinimapSprite, "waypoint"), item.MinimapSprite);
            return assets.ToArray();
        }

        private Sprite GetSprite(string id) => spriteLibrary != null ? spriteLibrary.GetSprite(id) : UnityStreamMiniMapSpriteLibrary.GetPredefinedSprite(id);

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

        private void DiscoverSceneObjects()
        {
            var renderers = FindObjectsOfType<Renderer>();
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (renderer is ParticleSystemRenderer) continue;
                if (renderer.GetComponentInParent<UnityStreamMiniMapElement>() != null) continue;
                if (renderer.GetComponentInParent<Canvas>() != null) continue;
                if (renderer.GetComponentInParent<Camera>() != null) continue;
                if (renderer.GetComponentInParent<UnityStreamClient>() != null) continue;
                var element = renderer.gameObject.AddComponent<UnityStreamMiniMapElement>();
                element.SetAutoDiscoveredCategory("object");
            }
        }

        private Vector2 GetTerrainCenter()
        {
            var min = GetWorldMin();
            var max = GetWorldMax();
            return (min + max) * 0.5f;
        }

        private Vector2 GetWorldMin()
        {
            if (!useTerrainBounds) return worldMin;
            var terrains = Terrain.activeTerrains;
            if (terrains == null || terrains.Length == 0) return worldMin;
            var minX = float.PositiveInfinity; var minZ = float.PositiveInfinity;
            foreach (var terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                var p = terrain.transform.position;
                minX = Mathf.Min(minX, p.x); minZ = Mathf.Min(minZ, p.z);
            }
            return float.IsInfinity(minX) ? worldMin : new Vector2(minX, minZ);
        }

        private Vector2 GetWorldMax()
        {
            if (!useTerrainBounds) return worldMax;
            var terrains = Terrain.activeTerrains;
            if (terrains == null || terrains.Length == 0) return worldMax;
            var maxX = float.NegativeInfinity; var maxZ = float.NegativeInfinity;
            foreach (var terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                var p = terrain.transform.position;
                var size = terrain.terrainData.size;
                maxX = Mathf.Max(maxX, p.x + size.x); maxZ = Mathf.Max(maxZ, p.z + size.z);
            }
            return float.IsInfinity(maxX) ? worldMax : new Vector2(maxX, maxZ);
        }

        private TerrainAsset[] BuildTerrainAssets()
        {
            var result = new List<TerrainAsset>();
            var terrains = Terrain.activeTerrains;
            if (terrains == null) return result.ToArray();
            foreach (var terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                var data = terrain.terrainData;
                var resolution = Mathf.Clamp(terrainTextureResolution, 32, 256);
                var heights = new float[resolution, resolution];
                var minHeight = float.PositiveInfinity; var maxHeight = float.NegativeInfinity;
                for (var y = 0; y < resolution; y++)
                    for (var x = 0; x < resolution; x++)
                    {
                        var u = x / (float)(resolution - 1);
                        var v = y / (float)(resolution - 1);
                        var h = data.GetInterpolatedHeight(u, v);
                        heights[y, x] = h;
                        minHeight = Mathf.Min(minHeight, h);
                        maxHeight = Mathf.Max(maxHeight, h);
                    }

                var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true)
                {
                    name = "UnityStream_MiniMap_Terrain_" + terrain.name,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                var pixels = new Color32[resolution * resolution];
                var light = new Vector3(-0.4f, 0.85f, -0.35f).normalized;
                for (var y = 0; y < resolution; y++)
                    for (var x = 0; x < resolution; x++)
                    {
                        var normalized = Mathf.InverseLerp(minHeight, maxHeight, heights[y, x]);
                        var baseColor = normalized < 0.25f
                            ? Color.Lerp(new Color(0.16f, 0.32f, 0.19f), new Color(0.25f, 0.48f, 0.25f), normalized / 0.25f)
                            : normalized < 0.65f
                                ? Color.Lerp(new Color(0.25f, 0.48f, 0.25f), new Color(0.53f, 0.55f, 0.32f), (normalized - 0.25f) / 0.4f)
                                : Color.Lerp(new Color(0.53f, 0.55f, 0.32f), new Color(0.72f, 0.73f, 0.70f), (normalized - 0.65f) / 0.35f);
                        var normal = data.GetInterpolatedNormal(x / (float)(resolution - 1), y / (float)(resolution - 1));
                        var shade = Mathf.Clamp(0.72f + Vector3.Dot(normal, light) * 0.28f, 0.55f, 1.08f);
                        baseColor *= shade;
                        pixels[y * resolution + x] = baseColor;
                    }
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                var encoded = Convert.ToBase64String(texture.EncodeToPNG());
                Destroy(texture);
                var position = terrain.transform.position;
                result.Add(new TerrainAsset
                {
                    id = terrain.GetInstanceID().ToString(),
                    minX = position.x,
                    maxX = position.x + data.size.x,
                    minZ = position.z,
                    maxZ = position.z + data.size.z,
                    dataUrl = "data:image/png;base64," + encoded
                });
            }
            return result.ToArray();
        }

        public static void Register(UnityStreamMiniMapElement element) { if (element != null) Elements.Add(element); }
        public static void Unregister(UnityStreamMiniMapElement element) { if (element != null) Elements.Remove(element); }
        public static void Register(UnityStreamMiniMapWaypoint waypoint) { if (waypoint != null) Waypoints.Add(waypoint); }
        public static void Unregister(UnityStreamMiniMapWaypoint waypoint) { if (waypoint != null) Waypoints.Remove(waypoint); }
    }
}
