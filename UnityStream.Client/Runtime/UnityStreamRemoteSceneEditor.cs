using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>
    /// Permite que un espectador autorizado de UnityStream coloque, seleccione y transforme
    /// únicamente los prefabs registrados explícitamente en este componente.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamRemoteSceneEditor : MonoBehaviour
    {
        [Serializable]
        private sealed class PrefabEntry
        {
            public string id;
            public GameObject prefab;
            public Sprite thumbnail;
        }

        [Serializable]
        private sealed class Command
        {
            public string type;
            public string prefabId;
            public string objectId;
            public string axis;
            public float degrees;
            public float x;
            public float y;
            public bool topView;
            public float value;
            public bool keyboardStep;
            public bool enabled;
        }

        [Serializable]
        private sealed class PrefabInfo
        {
            public string id;
            public string name;
            public string image;
        }

        [Serializable]
        private sealed class PrefabList
        {
            public string type = "editor.prefabs";
            public PrefabInfo[] items;
        }

        [Serializable]
        private sealed class EditorResponse
        {
            public string type;
            public bool success;
            public string message;
            public string objectId;
            public string prefabId;
            public float x;
            public float y;
            public float z;
            public float screenX;
            public float screenY;
            public float screenLeft;
            public float screenTop;
            public float screenWidth;
            public float screenHeight;
            public float axisXAngle;
            public float axisYAngle;
            public float axisZAngle;
            public bool topView;
        }

        [Serializable]
        private sealed class RuntimeObject
        {
            public string id;
            public string prefabId;
            public GameObject instance;
        }

        [Serializable]
        private sealed class CreatedObjectInfo
        {
            public string id;
            public string name;
            public string prefabId;
        }

        [Serializable]
        private sealed class CreatedObjectList
        {
            public string type = "editor.objects";
            public CreatedObjectInfo[] items;
        }

        [Header("Editor connection")]
        [SerializeField] private UnityStreamClient streamClient;
        [SerializeField] private bool editorEnabled = true;

        [Header("Allowed prefabs")]
        [SerializeField] private List<PrefabEntry> allowedPrefabs = new List<PrefabEntry>();

        [Header("Miniaturas automáticas")]
        [SerializeField] private bool generateMissingThumbnails = true;
        [SerializeField, Range(64, 256)] private int thumbnailResolution = 128;
        [SerializeField, Range(8, 31)] private int thumbnailLayer = 31;
        [SerializeField] private Color thumbnailBackground = new Color(0.08f, 0.11f, 0.15f, 1f);

        [Header("Placement")]
        [SerializeField] private LayerMask placementLayers = ~0;
        [SerializeField, Min(1f)] private float raycastDistance = 500f;

        [Header("Vista de planta")]
        [SerializeField] private bool createTopViewCamera = true;
        [SerializeField] private Vector3 topViewCenter = Vector3.zero;
        [SerializeField, Min(5f)] private float topViewHeight = 80f;
        [SerializeField, Min(5f)] private float topViewOrthographicSize = 25f;
        [SerializeField, Range(320, 1280)] private int topViewWidth = 640;
        [SerializeField, Range(240, 720)] private int topViewHeightPixels = 360;

        [Header("Vista cercana del objeto")]
        [SerializeField] private bool createPerspectivePreviewCamera = true;
        [SerializeField, Range(320, 960)] private int previewWidth = 480;
        [SerializeField, Range(180, 540)] private int previewHeight = 270;
        [SerializeField, Range(25f, 70f)] private float previewFieldOfView = 38f;
        [SerializeField, Min(1.2f)] private float previewDistanceMultiplier = 3.5f;
        [SerializeField] private Vector3 previewViewDirection = new Vector3(1f, 0.65f, -1f);

        [Header("Transformación por teclado")]
        [SerializeField, Min(0.01f)] private float keyboardMoveStep = 0.25f;
        [SerializeField, Range(1f, 90f)] private float keyboardRotationStep = 15f;
        private Camera _topViewCamera;
        private Camera _perspectivePreviewCamera;
        private string _perspectivePreviewObjectId;
        private Vector3 _perspectivePreviewPositionOffset;
        private Vector3 _topViewInitialPosition;
        private float _topViewInitialOrthographicSize;

        private readonly Dictionary<string, GameObject> _prefabs = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, string> _thumbnailCache = new Dictionary<string, string>();
        private readonly Dictionary<string, RuntimeObject> _objects = new Dictionary<string, RuntimeObject>();
        private readonly Dictionary<EntityId, RuntimeObject> _objectsByInstance = new Dictionary<EntityId, RuntimeObject>();
        private readonly Dictionary<string, string> _selectedByViewer = new Dictionary<string, string>();
        private readonly Dictionary<string, bool> _activeTopViewByViewer = new Dictionary<string, bool>();
        private readonly Dictionary<string, bool> _topViewWorkspaceByViewer = new Dictionary<string, bool>();
        private readonly Dictionary<string, float> _savedTopViewZoomByViewer = new Dictionary<string, float>();
        private readonly Dictionary<string, bool> _topViewFollowByViewer = new Dictionary<string, bool>();
        private int _nextObjectId;
        [SerializeField, Range(5f, 30f)] private float overlayUpdatesPerSecond = 15f;
        private float _overlayUpdateElapsed;

        // ── Actualización en ejecución y sincronización de superposiciones ──────
        private void Update()
        {
            UpdatePerspectivePreviewCamera();
            UpdateTopViewFollow();
            if (!editorEnabled || _selectedByViewer.Count == 0)
                return;

            var interval = 1f / Mathf.Clamp(overlayUpdatesPerSecond, 5f, 30f);
            _overlayUpdateElapsed += Time.unscaledDeltaTime;
            if (_overlayUpdateElapsed < interval)
                return;

            _overlayUpdateElapsed = 0f;
            foreach (var selection in _selectedByViewer)
            {
                if (!_objects.TryGetValue(selection.Value, out var selected) || selected.instance == null)
                    continue;

                // Proyectar nuevamente los límites actuales del objeto seleccionado mediante
                // la cámara activa del espectador para que las superposiciones del navegador sigan
                // el movimiento, el zoom y el desplazamiento de la vista en planta, aunque el objeto no se mueva.
                SendResult(selection.Key, "object.overlay", true, string.Empty,
                    selected.id, selected.prefabId, selected.instance.transform.position);
            }
        }

        // ── Creación y configuración de cámaras auxiliares ────────────────────
        private void Awake()
        {
            if (streamClient == null)
                streamClient = FindObjectOfType<UnityStreamClient>();

            RebuildPrefabCatalog();
            if (createTopViewCamera)
                CreateTopViewCamera();
            if (createPerspectivePreviewCamera)
                CreatePerspectivePreviewCamera();
        }

        private void CreateTopViewCamera()
        {
            var cameraObject = new GameObject("UnityStream - Vista de planta");
            cameraObject.transform.position = topViewCenter + Vector3.up * topViewHeight;
            cameraObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cameraObject.transform.SetParent(transform, true);
            _topViewCamera = cameraObject.AddComponent<Camera>();
            _topViewCamera.orthographic = true;
            _topViewCamera.orthographicSize = topViewOrthographicSize;
            _topViewInitialPosition = cameraObject.transform.position;
            _topViewInitialOrthographicSize = topViewOrthographicSize;
            _topViewCamera.clearFlags = CameraClearFlags.Skybox;
            _topViewCamera.depth = -10f;
            _topViewCamera.enabled = false;
            cameraObject.AddComponent<UnityStreamCaptureCamera>();
            _topViewCamera.enabled = false;
            if (streamClient != null)
                streamClient.RegisterSecondaryTopViewCamera(_topViewCamera, topViewWidth, topViewHeightPixels);
        }

        private void CreatePerspectivePreviewCamera()
        {
            var cameraObject = new GameObject("UnityStream - Vista cercana del objeto");
            cameraObject.transform.SetParent(transform, false);
            _perspectivePreviewCamera = cameraObject.AddComponent<Camera>();
            _perspectivePreviewCamera.orthographic = false;
            _perspectivePreviewCamera.fieldOfView = Mathf.Clamp(previewFieldOfView, 25f, 70f);
            _perspectivePreviewCamera.clearFlags = CameraClearFlags.Skybox;
            _perspectivePreviewCamera.depth = -9f;
            _perspectivePreviewCamera.enabled = false;
            cameraObject.AddComponent<UnityStreamCaptureCamera>();
            if (streamClient != null)
                streamClient.RegisterSecondaryPreviewCamera(_perspectivePreviewCamera, previewWidth, previewHeight);
        }

        private void UpdatePerspectivePreviewCamera()
        {
            if (_perspectivePreviewCamera == null) return;

            RuntimeObject selected = null;
            foreach (var selection in _selectedByViewer)
            {
                if (_objects.TryGetValue(selection.Value, out selected) && selected.instance != null)
                    break;
                selected = null;
            }

            if (selected == null)
            {
                _perspectivePreviewObjectId = null;
                return;
            }

            // La cámara cercana acompaña la posición del objeto seleccionado,
            // pero conserva su orientación y su desplazamiento aunque el objeto rote.
            if (_perspectivePreviewObjectId == selected.id)
            {
                _perspectivePreviewCamera.transform.position =
                    selected.instance.transform.position + _perspectivePreviewPositionOffset;
                return;
            }

            // Calcular el encuadre inicial únicamente al cambiar la selección.
            var renderers = selected.instance.GetComponentsInChildren<Renderer>();
            Bounds bounds;
            if (renderers != null && renderers.Length > 0)
            {
                bounds = renderers[0].bounds;
                for (var i = 1; i < renderers.Length; i++)
                    bounds.Encapsulate(renderers[i].bounds);
            }
            else
            {
                bounds = new Bounds(selected.instance.transform.position, Vector3.one);
            }

            var radius = Mathf.Max(bounds.extents.magnitude, 0.35f);
            var direction = previewViewDirection.sqrMagnitude > 0.001f
                ? previewViewDirection.normalized
                : new Vector3(1f, 0.65f, -1f).normalized;
            var distance = Mathf.Max(1.2f, radius * previewDistanceMultiplier);
            var target = bounds.center;

            _perspectivePreviewCamera.transform.position = target + direction * distance;
            _perspectivePreviewCamera.transform.rotation =
                Quaternion.LookRotation(target - _perspectivePreviewCamera.transform.position, Vector3.up);
            _perspectivePreviewPositionOffset =
                _perspectivePreviewCamera.transform.position - selected.instance.transform.position;
            _perspectivePreviewCamera.fieldOfView = previewFieldOfView;
            _perspectivePreviewCamera.nearClipPlane = Mathf.Max(0.01f, distance / 1000f);
            _perspectivePreviewCamera.farClipPlane = Mathf.Max(100f, distance * 20f);

            _perspectivePreviewObjectId = selected.id;
        }
        // ── Ciclo de vida del componente y suscripciones de espectadores ──────
        private void Start()
        {
            if (streamClient == null)
                streamClient = FindObjectOfType<UnityStreamClient>();
            if (streamClient != null && _topViewCamera != null)
                streamClient.RegisterSecondaryTopViewCamera(_topViewCamera, topViewWidth, topViewHeightPixels);
            if (streamClient != null && _perspectivePreviewCamera != null)
                streamClient.RegisterSecondaryPreviewCamera(_perspectivePreviewCamera, previewWidth, previewHeight);
        }

        private void OnEnable()
        {
            if (streamClient == null)
                streamClient = FindObjectOfType<UnityStreamClient>();
            if (streamClient == null) return;

            streamClient.ViewerConnected += OnViewerConnected;
            streamClient.RemoteControlChannelOpened += OnControlChannelOpened;
            streamClient.RemoteControlMessageReceived += OnControlMessage;
            streamClient.ViewerDisconnected += OnViewerDisconnected;
        }

        private void OnDisable()
        {
            if (streamClient == null) return;
            streamClient.ViewerConnected -= OnViewerConnected;
            streamClient.RemoteControlChannelOpened -= OnControlChannelOpened;
            streamClient.RemoteControlMessageReceived -= OnControlMessage;
            streamClient.ViewerDisconnected -= OnViewerDisconnected;
        }

        // ── Conexión de espectadores y permisos del editor ────────────────────
        private void OnViewerConnected(string viewerId)
        {
            if (!string.IsNullOrWhiteSpace(viewerId))
                _topViewFollowByViewer[viewerId] = true;
        }

        private void OnViewerDisconnected(string viewerId)
        {
            _topViewFollowByViewer.Remove(viewerId);
            _selectedByViewer.Remove(viewerId);
            _activeTopViewByViewer.Remove(viewerId);
        }

        // ── Catálogo de prefabs permitidos y generación de miniaturas ─────────
        private void RebuildPrefabCatalog()
        {
            _prefabs.Clear();
            _thumbnailCache.Clear();
            foreach (var entry in allowedPrefabs)
            {
                if (entry == null || entry.prefab == null || string.IsNullOrWhiteSpace(entry.id))
                    continue;

                var id = entry.id.Trim();
                if (_prefabs.ContainsKey(id))
                {
                    Debug.LogWarning("[UnityStream Editor] Prefab ID duplicado: " + id);
                    continue;
                }
                _prefabs.Add(id, entry.prefab);
            }
        }

        private void OnControlChannelOpened(string viewerId)
        {
            if (!editorEnabled) return;
            SendPrefabCatalog(viewerId);
        }

        private void SendPrefabCatalog(string viewerId)
        {
            var items = new List<PrefabInfo>();
            foreach (var entry in allowedPrefabs)
            {
                if (entry == null || entry.prefab == null || string.IsNullOrWhiteSpace(entry.id) ||
                    !_prefabs.ContainsKey(entry.id.Trim()))
                    continue;

                items.Add(new PrefabInfo
                {
                    id = entry.id.Trim(),
                    name = entry.prefab.name,
                    image = GetPrefabThumbnail(entry)
                });
            }

            var catalog = new PrefabList { items = items.ToArray() };
            var json = JsonUtility.ToJson(catalog);
            // Mantener el catálogo por debajo del límite habitual de tamaño de mensaje del canal de datos WebRTC.
            for (var i = catalog.items.Length - 1; json.Length > 48000 && i >= 0; i--)
            {
                if (string.IsNullOrEmpty(catalog.items[i].image))
                    continue;
                catalog.items[i].image = string.Empty;
                json = JsonUtility.ToJson(catalog);
            }

            streamClient.SendRemoteControlMessage(viewerId, json);
        }

        private string GetPrefabThumbnail(PrefabEntry entry)
        {
            if (entry == null || entry.prefab == null)
                return string.Empty;

            // Si se asignó un Sprite manualmente, tendrá prioridad sobre la vista previa generada.
            if (entry.thumbnail != null)
                return CreateThumbnailDataUrl(entry.thumbnail);

            if (!generateMissingThumbnails)
                return string.Empty;

            var id = entry.id.Trim();
            if (_thumbnailCache.TryGetValue(id, out var cached))
                return cached;

            var generated = GeneratePrefabThumbnail(entry.prefab);
            _thumbnailCache[id] = generated;
            return generated;
        }

        /// <summary>
        /// Renders a prefab in an isolated preview layer. This works in player builds
        /// and does not require UnityEditor or a manually assigned Sprite.
        /// </summary>
        private string GeneratePrefabThumbnail(GameObject prefab)
        {
            if (prefab == null)
                return string.Empty;

            GameObject previewRoot = null;
            RenderTexture renderTexture = null;
            Texture2D readback = null;
            var previousActiveRenderTexture = RenderTexture.active;

            try
            {
                previewRoot = new GameObject("UnityStream - Prefab Preview");
                previewRoot.hideFlags = HideFlags.HideAndDontSave;
                previewRoot.SetActive(false);

                var previewInstance = Instantiate(prefab, previewRoot.transform, false);
                previewInstance.name = prefab.name + " (Preview)";
                SetLayerRecursively(previewInstance, thumbnailLayer);

                // Evitar que las copias de vista previa ejecuten lógica de juego o física.
                foreach (var behaviour in previewInstance.GetComponentsInChildren<MonoBehaviour>(true))
                    behaviour.enabled = false;
                foreach (var animator in previewInstance.GetComponentsInChildren<Animator>(true))
                    animator.enabled = false;
                foreach (var audio in previewInstance.GetComponentsInChildren<AudioSource>(true))
                    audio.enabled = false;
                foreach (var collider in previewInstance.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                foreach (var body in previewInstance.GetComponentsInChildren<Rigidbody>(true))
                {
                    body.isKinematic = true;
                    body.detectCollisions = false;
                }
                foreach (var previewCamera_ in previewInstance.GetComponentsInChildren<Camera>(true))
                    previewCamera_.enabled = false;
                foreach (var previewLight_ in previewInstance.GetComponentsInChildren<Light>(true))
                    previewLight_.enabled = false;

                var renderers = previewInstance.GetComponentsInChildren<Renderer>(true);
                var hasBounds = false;
                var bounds = new Bounds(previewInstance.transform.position, Vector3.one * 0.1f);
                foreach (var renderer in renderers)
                {
                    if (renderer == null || !renderer.enabled)
                        continue;

                    if (!hasBounds)
                    {
                        bounds = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }

                if (!hasBounds)
                {
                    Debug.LogWarning("[UnityStream Editor] No se generó miniatura para '" + prefab.name +
                        "': el prefab no contiene Renderer.");
                    return string.Empty;
                }

                var resolution = Mathf.Clamp(thumbnailResolution, 64, 256);
                var previewCameraObject = new GameObject("Preview Camera");
                previewCameraObject.transform.SetParent(previewRoot.transform, false);
                previewCameraObject.layer = thumbnailLayer;
                var previewCamera = previewCameraObject.AddComponent<Camera>();
                previewCamera.enabled = false;
                previewCamera.orthographic = true;
                previewCamera.aspect = 1f;
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = thumbnailBackground;
                previewCamera.cullingMask = 1 << thumbnailLayer;
                previewCamera.useOcclusionCulling = false;
                previewCamera.allowHDR = false;
                previewCamera.allowMSAA = false;
                previewCamera.nearClipPlane = 0.01f;
                previewCamera.farClipPlane = 10000f;

                var lightObject = new GameObject("Preview Light");
                lightObject.transform.SetParent(previewRoot.transform, false);
                lightObject.layer = thumbnailLayer;
                lightObject.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
                var previewLight = lightObject.AddComponent<Light>();
                previewLight.type = LightType.Directional;
                previewLight.intensity = 1.25f;
                previewLight.shadows = LightShadows.None;
                previewLight.cullingMask = 1 << thumbnailLayer;

                var radius = Mathf.Max(bounds.extents.magnitude, 0.1f);
                var direction = new Vector3(1f, 0.8f, 1f).normalized;
                previewCamera.transform.position = bounds.center + direction * (radius * 3.5f);
                previewCamera.transform.rotation = Quaternion.LookRotation(bounds.center - previewCamera.transform.position, Vector3.up);
                previewCamera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z, radius * 0.62f) * 1.35f;

                renderTexture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32);
                renderTexture.name = "UnityStream Prefab Thumbnail";
                renderTexture.Create();
                previewCamera.targetTexture = renderTexture;

                previewRoot.SetActive(true);
                previewCamera.Render();

                RenderTexture.active = renderTexture;
                readback = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
                readback.Apply(false, false);

                var png = readback.EncodeToPNG();
                while (png != null && png.Length > 24 * 1024 && readback.width > 64)
                {
                    var reducedSize = Mathf.Max(64, readback.width / 2);
                    readback.Reinitialize(reducedSize, reducedSize, TextureFormat.RGBA32, false);
                    readback.Apply(false, false);
                    png = readback.EncodeToPNG();
                }

                if (png == null || png.Length > 24 * 1024)
                {
                    Debug.LogWarning("[UnityStream Editor] Miniatura generada para '" + prefab.name +
                        "' supera el límite de 24 KB incluso a 64 × 64.");
                    return string.Empty;
                }

                return "data:image/png;base64," + Convert.ToBase64String(png);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UnityStream Editor] No se pudo generar la miniatura de '" +
                    prefab.name + "': " + exception.Message);
                return string.Empty;
            }
            finally
            {
                RenderTexture.active = previousActiveRenderTexture;
                if (readback != null)
                    DestroyImmediate(readback);
                if (renderTexture != null)
                {
                    renderTexture.Release();
                    DestroyImmediate(renderTexture);
                }
                if (previewRoot != null)
                    DestroyImmediate(previewRoot);
            }
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            if (target == null)
                return;

            target.layer = layer;
            foreach (Transform child in target.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private static string CreateThumbnailDataUrl(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null || !sprite.texture.isReadable)
                return string.Empty;

            try
            {
                var rect = sprite.rect;
                var source = sprite.texture.GetPixels(
                    Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y),
                    Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height));
                var width = Mathf.Clamp(Mathf.RoundToInt(rect.width), 1, 128);
                var height = Mathf.Clamp(Mathf.RoundToInt(rect.height), 1, 128);
                var thumbnail = new Texture2D(width, height, TextureFormat.RGBA32, false);
                var pixels = new Color[width * height];

                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                    {
                        var sourceX = Mathf.Min(Mathf.RoundToInt((x + 0.5f) * rect.width / width), Mathf.RoundToInt(rect.width) - 1);
                        var sourceY = Mathf.Min(Mathf.RoundToInt((y + 0.5f) * rect.height / height), Mathf.RoundToInt(rect.height) - 1);
                        pixels[y * width + x] = source[sourceY * Mathf.RoundToInt(rect.width) + sourceX];
                    }

                thumbnail.SetPixels(pixels);
                thumbnail.Apply(false, false);
                var png = thumbnail.EncodeToPNG();
                Destroy(thumbnail);
                if (png == null || png.Length > 24 * 1024)
                {
                    Debug.LogWarning("[UnityStream Editor] Miniatura omitida: supera 24 KB.");
                    return string.Empty;
                }

                return "data:image/png;base64," + Convert.ToBase64String(png);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UnityStream Editor] No se pudo generar la miniatura. Comprueba Read/Write en la textura: " + exception.Message);
                return string.Empty;
            }
        }

        // ── Protocolo del editor remoto y distribución de comandos ────────────
        private void OnControlMessage(string viewerId, string json)
        {
            if (!editorEnabled || string.IsNullOrWhiteSpace(json) || json.Length > 4096)
                return;

            Command command;
            try { command = JsonUtility.FromJson<Command>(json); }
            catch { return; }
            if (command == null || string.IsNullOrWhiteSpace(command.type))
                return;

            var requiresEditorView = command.type.StartsWith("object.", StringComparison.Ordinal);
            var requiresTopViewWorkspace =
                command.type.StartsWith("topView.", StringComparison.Ordinal) &&
                command.type != "topView.follow" &&
                command.type != "topView.workspace";

            var editorViewActive = _activeTopViewByViewer.TryGetValue(viewerId, out var editViewActive) && editViewActive;
            var topViewWorkspaceActive = _topViewWorkspaceByViewer.TryGetValue(viewerId, out var workspaceActive) && workspaceActive;

            if ((requiresEditorView && !editorViewActive) ||
                (requiresTopViewWorkspace && !topViewWorkspaceActive))
            {
                SendResult(viewerId, "editor.denied", false,
                    requiresEditorView
                        ? "La edición sólo está disponible dentro del editor."
                        : "La vista de mapa no está activa.");
                return;
            }

            switch (command.type)
            {
                case "editor.list":
                    SendPrefabCatalog(viewerId);
                    SendCreatedObjects(viewerId);
                    break;
                case "editor.view":
                    _activeTopViewByViewer[viewerId] = command.topView;
                    break;
                case "topView.follow":
                    _topViewFollowByViewer[viewerId] = command.enabled;
                    break;
                case "topView.workspace":
                    _topViewWorkspaceByViewer[viewerId] = command.enabled;
                    break;
                case "topView.zoom.save":
                    if (_topViewCamera != null)
                        _savedTopViewZoomByViewer[viewerId] = _topViewCamera.orthographicSize;
                    break;
                case "topView.zoom.restore":
                    RestoreTopViewZoom(viewerId);
                    break;
                case "object.place":
                    PlaceObject(viewerId, command);
                    break;
                case "object.select":
                    SelectObject(viewerId, command);
                    break;
                case "object.deselect":
                    DeselectObject(viewerId);
                    break;
                case "object.move":
                    MoveSelectedObject(viewerId, command);
                    break;
                case "object.translate":
                    TranslateSelectedObject(viewerId, command);
                    break;
                case "object.project":
                    ProjectSelectedObject(viewerId, command);
                    break;
                case "object.rotate":
                    RotateSelectedObject(viewerId, command);
                    break;
                case "object.delete":
                    DeleteSelectedObject(viewerId);
                    break;
                case "topView.zoom":
                    AdjustTopViewZoom(viewerId, command.value);
                    break;
                case "topView.pan":
                    PanTopView(viewerId, command.x, command.y);
                    break;
                case "topView.reset":
                    ResetTopView(viewerId);
                    break;
                case "topView.focus":
                    FocusTopViewOnObject(viewerId, command.objectId);
                    break;
            }
        }

        // ── Navegación de la vista en planta e interacción con la cámara ──────
        private void ProjectSelectedObject(string viewerId, Command command)
        {
            _activeTopViewByViewer[viewerId] = command.topView;
            if (!_selectedByViewer.TryGetValue(viewerId, out var selectedId) ||
                !_objects.TryGetValue(selectedId, out var selected) || selected.instance == null)
                return;
            SendResult(viewerId, "object.projected", true, "Gizmo actualizado en la vista activa.",
                selected.id, selected.prefabId, selected.instance.transform.position);
        }

        private void UpdateTopViewFollow()
        {
            if (_topViewCamera == null || streamClient == null || _topViewFollowByViewer.Count == 0)
                return;

            foreach (var follow in _topViewFollowByViewer)
            {
                if (_topViewFollowByViewer.TryGetValue(follow.Key, out var followEnabled) && !followEnabled)
                    continue;

                // Seguir la cámara que actualmente transmite la vista principal de este espectador,
                // no la cámara asociada al prefab u objeto seleccionado en el editor.
                var mainViewCamera = streamClient.GetViewerCamera(follow.Key);
                if (mainViewCamera == null)
                    continue;

                var target = mainViewCamera.transform.position;
                var current = _topViewCamera.transform.position;
                var next = Vector3.Lerp(current, new Vector3(target.x, current.y, target.z),
                    1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
                _topViewCamera.transform.position = next;
            }
        }

        private void RestoreTopViewZoom(string viewerId)
        {
            if (_topViewCamera == null ||
                !_savedTopViewZoomByViewer.TryGetValue(viewerId, out var savedZoom))
                return;

            _topViewCamera.orthographicSize = Mathf.Clamp(savedZoom, 2f, 500f);
            _savedTopViewZoomByViewer.Remove(viewerId);
            SendTopViewResult(viewerId, "Se restauró el zoom anterior del mapa.");
        }

        private void AdjustTopViewZoom(string viewerId, float factor)
        {
            if (_topViewCamera == null || !IsFinite(factor) || factor <= 0f || factor < 0.5f || factor > 2f)
                return;

            _topViewCamera.orthographicSize = Mathf.Clamp(_topViewCamera.orthographicSize * factor, 2f, 500f);
            SendTopViewResult(viewerId, "Vista de planta: zoom actualizado.");
        }

        private void PanTopView(string viewerId, float normalizedDeltaX, float normalizedDeltaY)
        {
            if (_topViewCamera == null || !IsFinite(normalizedDeltaX) || !IsFinite(normalizedDeltaY) ||
                Mathf.Abs(normalizedDeltaX) > 1f || Mathf.Abs(normalizedDeltaY) > 1f)
                return;

            var worldWidth = _topViewCamera.orthographicSize * 2f * _topViewCamera.aspect;
            var worldHeight = _topViewCamera.orthographicSize * 2f;
            var delta = (-_topViewCamera.transform.right * normalizedDeltaX * worldWidth) +
                        (_topViewCamera.transform.up * normalizedDeltaY * worldHeight);
            _topViewCamera.transform.position += delta;
            SendTopViewResult(viewerId, "Vista de planta desplazada.");
        }

        private void ResetTopView(string viewerId)
        {
            if (_topViewCamera == null) return;
            _topViewCamera.transform.position = _topViewInitialPosition;
            _topViewCamera.orthographicSize = _topViewInitialOrthographicSize;
            SendTopViewResult(viewerId, "Vista de planta restablecida.");
        }

        private void FocusTopViewOnObject(string viewerId, string objectId)
        {
            if (_topViewCamera == null || string.IsNullOrWhiteSpace(objectId) ||
                !_objects.TryGetValue(objectId, out var target) || target.instance == null)
            {
                SendTopViewResult(viewerId, "No se encontró el objeto para centrar la vista.");
                return;
            }

            var position = target.instance.transform.position;
            var cameraPosition = _topViewCamera.transform.position;
            _topViewCamera.transform.position = new Vector3(position.x, cameraPosition.y, position.z);

            // Centrar desde la lista también debe seleccionar el objeto para habilitar
            // inmediatamente el gizmo y las herramientas de movimiento/rotación.
            _activeTopViewByViewer[viewerId] = true;
            _selectedByViewer[viewerId] = target.id;
            SendResult(viewerId, "object.selected", true,
                "Vista centrada y objeto seleccionado: " + target.instance.name + ".",
                target.id, target.prefabId, position);
        }

        // ── Inventario de objetos de escena y respuestas del editor ──────────
        private void SendCreatedObjects(string viewerId)
        {
            if (streamClient == null) return;
            var items = new List<CreatedObjectInfo>();
            foreach (var entry in _objects.Values)
            {
                if (entry == null || entry.instance == null) continue;
                items.Add(new CreatedObjectInfo
                {
                    id = entry.id,
                    name = entry.instance.name,
                    prefabId = entry.prefabId
                });
            }

            items.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            streamClient.SendRemoteControlMessage(viewerId, JsonUtility.ToJson(new CreatedObjectList
            {
                items = items.ToArray()
            }));
        }

        private void SendTopViewResult(string viewerId, string message)
        {
            if (streamClient == null) return;
            streamClient.SendRemoteControlMessage(viewerId, JsonUtility.ToJson(new EditorResponse
            {
                type = "topView.updated",
                success = true,
                message = message
            }));
        }

        private Camera GetCommandCamera(string viewerId, bool topView)
        {
            if (topView && _topViewCamera != null) return _topViewCamera;
            return streamClient != null ? streamClient.GetViewerCamera(viewerId) : null;
        }

        private bool TryGetGroundPoint(string viewerId, float x, float y, out Vector3 point, bool topView = false)
        {
            point = default;
            var camera = GetCommandCamera(viewerId, topView);
            if (camera == null || x < 0f || x > 1f || y < 0f || y > 1f)
                return false;

            var ray = camera.ViewportPointToRay(new Vector3(x, y, 0f));
            if (!Physics.Raycast(ray, out var hit, raycastDistance, placementLayers, QueryTriggerInteraction.Ignore))
                return false;

            point = hit.point;
            return true;
        }

        // ── Colocación y selección de objetos en la escena ───────────────────
        private void PlaceObject(string viewerId, Command command)
        {
            _activeTopViewByViewer[viewerId] = command.topView;
            if (!_prefabs.TryGetValue(command.prefabId ?? string.Empty, out var prefab))
            {
                SendResult(viewerId, "object.placed", false, "Prefab no permitido o inexistente.");
                return;
            }
            if (!TryGetGroundPoint(viewerId, command.x, command.y, out var point, command.topView))
            {
                SendResult(viewerId, "object.placed", false, "No se encontró una superficie en ese punto. Comprueba que el terreno tenga Collider y esté en las capas permitidas.");
                return;
            }

            var instance = Instantiate(prefab, point, prefab.transform.rotation);
            var id = "obj-" + (++_nextObjectId).ToString("D6");
            var runtimeObject = new RuntimeObject { id = id, prefabId = command.prefabId, instance = instance };
            _objects[id] = runtimeObject;
            _objectsByInstance[instance.GetEntityId()] = runtimeObject;
            _selectedByViewer[viewerId] = id;

            SendResult(viewerId, "object.placed", true, "Objeto creado y seleccionado.", id, command.prefabId, point);
            SendCreatedObjects(viewerId);
        }

        private void DeselectObject(string viewerId)
        {
            _selectedByViewer.Remove(viewerId);
            SendResult(viewerId, "object.deselected", true, "Selección cancelada.");
        }

        private void SelectObject(string viewerId, Command command)
        {
            _activeTopViewByViewer[viewerId] = command.topView;
            var camera = GetCommandCamera(viewerId, command.topView);
            if (camera == null || command.x < 0f || command.x > 1f || command.y < 0f || command.y > 1f)
            {
                SendResult(viewerId, "object.selected", false, "Cámara o coordenadas no válidas.");
                return;
            }

            var ray = camera.ViewportPointToRay(new Vector3(command.x, command.y, 0f));
            if (!Physics.Raycast(ray, out var hit, raycastDistance, placementLayers, QueryTriggerInteraction.Ignore))
            {
                _selectedByViewer.Remove(viewerId);
                SendResult(viewerId, "object.selected", false, "No se encontró ningún objeto editable.");
                return;
            }

            var current = hit.collider.transform;
            RuntimeObject found = null;
            while (current != null && found == null)
            {
                if (_objectsByInstance.TryGetValue(current.gameObject.GetEntityId(), out found))
                    break;
                current = current.parent;
            }

            if (found == null)
            {
                _selectedByViewer.Remove(viewerId);
                SendResult(viewerId, "object.selected", false, "El objeto pulsado no pertenece al editor.");
                return;
            }

            _selectedByViewer[viewerId] = found.id;
            SendResult(viewerId, "object.selected", true, "Objeto seleccionado.", found.id, found.prefabId, found.instance.transform.position);
        }

        // ── Transformación de objetos: mover, trasladar y rotar ──────────────
        private void MoveSelectedObject(string viewerId, Command command)
        {
            if (string.IsNullOrWhiteSpace(command.axis))
                _activeTopViewByViewer[viewerId] = command.topView;
            if (!_selectedByViewer.TryGetValue(viewerId, out var selectedId) ||
                !_objects.TryGetValue(selectedId, out var selected) ||
                selected.instance == null)
            {
                SendResult(viewerId, "object.moved", false, "Primero selecciona un objeto.");
                return;
            }

            Vector3 point;
            if (!string.IsNullOrWhiteSpace(command.axis))
            {
                if (!TryGetAxisConstrainedPoint(viewerId, command.x, command.y, selected.instance.transform.position, command.axis, out point))
                {
                    SendResult(viewerId, "object.moved", false, "No se pudo calcular el movimiento sobre ese eje.");
                    return;
                }
            }
            else if (!TryGetGroundPoint(viewerId, command.x, command.y, out point, command.topView))
            {
                SendResult(viewerId, "object.moved", false, "No se encontró una superficie en ese punto.");
                return;
            }

            selected.instance.transform.position = point;
            SendResult(viewerId, "object.moved", true, "Objeto reubicado.", selected.id, selected.prefabId, point);
        }

        private bool TryGetAxisConstrainedPoint(string viewerId, float x, float y, Vector3 origin, string axisName, out Vector3 point)
        {
            point = origin;
            var camera = GetActiveCamera(viewerId);
            if (camera == null || x < 0f || x > 1f || y < 0f || y > 1f) return false;
            Vector3 axis;
            switch ((axisName ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "x": axis = Vector3.right; break;
                case "y": axis = Vector3.up; break;
                case "z": axis = Vector3.forward; break;
                default: return false;
            }
            var ray = camera.ViewportPointToRay(new Vector3(x, y, 0f));
            var direction = ray.direction.normalized;
            var offset = ray.origin - origin;
            var dot = Vector3.Dot(direction, axis);
            var denominator = 1f - dot * dot;
            if (Mathf.Abs(denominator) < 0.0001f) return false;
            var distanceAlongAxis = (Vector3.Dot(axis, offset) - dot * Vector3.Dot(direction, offset)) / denominator;
            point = origin + axis * distanceAlongAxis;
            return IsFinite(point.x) && IsFinite(point.y) && IsFinite(point.z);
        }

        private void TranslateSelectedObject(string viewerId, Command command)
        {
            if (!_selectedByViewer.TryGetValue(viewerId, out var selectedId) ||
                !_objects.TryGetValue(selectedId, out var selected) || selected.instance == null)
            {
                SendResult(viewerId, "object.moved", false, "Primero selecciona un objeto.");
                return;
            }
            if (!IsFinite(command.value) || Mathf.Abs(command.value) < 0.0001f || Mathf.Abs(command.value) > 1f)
            {
                SendResult(viewerId, "object.moved", false, "Desplazamiento no válido.");
                return;
            }
            Vector3 axis;
            switch ((command.axis ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "x": axis = Vector3.right; break;
                case "y": axis = Vector3.up; break;
                case "z": axis = Vector3.forward; break;
                default:
                    SendResult(viewerId, "object.moved", false, "Eje de movimiento no válido.");
                    return;
            }
            selected.instance.transform.position += axis * command.value * keyboardMoveStep;
            SendResult(viewerId, "object.moved", true, "Objeto desplazado sobre el eje " +
                command.axis.ToUpperInvariant() + ".", selected.id, selected.prefabId, selected.instance.transform.position);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private void DeleteSelectedObject(string viewerId)
        {
            if (!_selectedByViewer.TryGetValue(viewerId, out var selectedId) ||
                !_objects.TryGetValue(selectedId, out var selected) || selected.instance == null)
            {
                SendResult(viewerId, "object.deleted", false, "Primero selecciona un objeto para eliminarlo.");
                return;
            }

            var instance = selected.instance;
            _objectsByInstance.Remove(instance.GetEntityId());
            _objects.Remove(selectedId);
            _selectedByViewer.Remove(viewerId);
            Destroy(instance);
            SendResult(viewerId, "object.deleted", true, "Instancia eliminada de la escena.");
            SendCreatedObjects(viewerId);
        }

        private void RotateSelectedObject(string viewerId, Command command)
        {
            if (!_selectedByViewer.TryGetValue(viewerId, out var selectedId) ||
                !_objects.TryGetValue(selectedId, out var selected) ||
                selected.instance == null)
            {
                SendResult(viewerId, "object.rotated", false, "Primero selecciona un objeto para rotarlo.");
                return;
            }

            var degrees = command.keyboardStep ? command.degrees * keyboardRotationStep : command.degrees;
            if (float.IsNaN(degrees) || float.IsInfinity(degrees) ||
                Mathf.Abs(degrees) < 0.01f || Mathf.Abs(degrees) > 360f)
            {
                SendResult(viewerId, "object.rotated", false, "Ángulo de rotación no válido.");
                return;
            }

            Vector3 axis;
            switch ((command.axis ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "x": axis = Vector3.right; break;
                case "y": axis = Vector3.up; break;
                case "z": axis = Vector3.forward; break;
                default:
                    SendResult(viewerId, "object.rotated", false, "Eje de rotación no válido.");
                    return;
            }

            selected.instance.transform.Rotate(axis, degrees, Space.World);
            SendResult(viewerId, "object.rotated", true,
                "Objeto rotado " + degrees.ToString("0.#") + "° sobre el eje " + command.axis.ToUpperInvariant() + ".",
                selected.id, selected.prefabId, selected.instance.transform.position);
        }

        // ── Proyección para los controles de objetos en el navegador ─────────
        private Camera GetActiveCamera(string viewerId)
        {
            return _activeTopViewByViewer.TryGetValue(viewerId, out var useTopView) && useTopView && _topViewCamera != null
                ? _topViewCamera
                : (streamClient != null ? streamClient.GetViewerCamera(viewerId) : null);
        }

        private Vector2 GetScreenPosition(string viewerId, Vector3 position)
        {
            var camera = GetActiveCamera(viewerId);
            if (camera == null) return new Vector2(-1f, -1f);
            var viewport = camera.WorldToViewportPoint(position);
            if (viewport.z <= 0f) return new Vector2(-1f, -1f);
            return new Vector2(viewport.x, viewport.y);
        }

        private float GetScreenAxisAngle(string viewerId, Vector3 position, Vector3 axis)
        {
            var camera = GetActiveCamera(viewerId);
            if (camera == null) return 0f;
            var origin = camera.WorldToViewportPoint(position);
            var endpoint = camera.WorldToViewportPoint(position + axis);
            if (origin.z <= 0f || endpoint.z <= 0f) return 0f;
            var dx = endpoint.x - origin.x;
            var dy = -(endpoint.y - origin.y);
            return Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
        }

        private bool TryGetScreenBounds(string viewerId, string objectId, out Vector4 bounds)
        {
            bounds = Vector4.zero;
            if (string.IsNullOrWhiteSpace(objectId) || !_objects.TryGetValue(objectId, out var runtimeObject) || runtimeObject.instance == null)
                return false;
            var camera = GetActiveCamera(viewerId);
            if (camera == null) return false;
            var renderers = runtimeObject.instance.GetComponentsInChildren<Renderer>();
            if (renderers == null || renderers.Length == 0) return false;
            var worldBounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++) worldBounds.Encapsulate(renderers[i].bounds);
            var minX = 1f; var minY = 1f; var maxX = 0f; var maxY = 0f; var any = false;
            var center = worldBounds.center; var ext = worldBounds.extents;
            for (var ix = -1; ix <= 1; ix += 2)
                for (var iy = -1; iy <= 1; iy += 2)
                    for (var iz = -1; iz <= 1; iz += 2)
                    {
                        var world = center + Vector3.Scale(ext, new Vector3(ix, iy, iz));
                        var screen = camera.WorldToViewportPoint(world);
                        if (screen.z <= 0f) continue;
                        any = true; minX = Mathf.Min(minX, screen.x); maxX = Mathf.Max(maxX, screen.x);
                        minY = Mathf.Min(minY, screen.y); maxY = Mathf.Max(maxY, screen.y);
                    }
            if (!any) return false;
            minX = Mathf.Clamp01(minX); maxX = Mathf.Clamp01(maxX); minY = Mathf.Clamp01(minY); maxY = Mathf.Clamp01(maxY);
            bounds = new Vector4(minX, 1f - maxY, Mathf.Max(0f, maxX - minX), Mathf.Max(0f, maxY - minY));
            return bounds.z > 0f && bounds.w > 0f;
        }

        private void SendResult(string viewerId, string type, bool success, string message,
            string objectId = null, string prefabId = null, Vector3 position = default)
        {
            if (streamClient == null) return;
            var response = new EditorResponse
            {
                type = type,
                success = success,
                message = message,
                objectId = objectId,
                prefabId = prefabId,
                x = position.x,
                y = position.y,
                z = position.z,
                axisXAngle = GetScreenAxisAngle(viewerId, position, Vector3.right),
                axisYAngle = GetScreenAxisAngle(viewerId, position, Vector3.up),
                axisZAngle = GetScreenAxisAngle(viewerId, position, Vector3.forward),
                topView = _activeTopViewByViewer.TryGetValue(viewerId, out var useTopView) && useTopView
            };
            if (success && TryGetScreenBounds(viewerId, objectId, out var screenBounds))
            {
                response.screenLeft = screenBounds.x;
                response.screenTop = screenBounds.y;
                response.screenWidth = screenBounds.z;
                response.screenHeight = screenBounds.w;
                // Anclar las acciones flotantes al centro de los límites visibles del objeto,
                // en lugar de hacerlo al pivote raíz del prefab, que puede estar lejos de su malla.
                response.screenX = screenBounds.x + screenBounds.z * 0.5f;
                response.screenY = 1f - (screenBounds.y + screenBounds.w * 0.5f);
            }
            else
            {
                var screenPosition = GetScreenPosition(viewerId, position);
                response.screenX = screenPosition.x;
                response.screenY = screenPosition.y;
            }
            streamClient.SendRemoteControlMessage(viewerId, JsonUtility.ToJson(response));
        }
    }
}
