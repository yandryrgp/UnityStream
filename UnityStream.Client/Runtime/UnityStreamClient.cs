using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.WebRTC;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityStream.Client
{
    /// <summary>
    /// Registra este proyecto de Unity y publica las cámaras disponibles para los espectadores de UnityStream.
    /// Cada espectador mantiene una conexión independiente y puede seleccionar una cámara distinta.
    /// </summary>
    public enum UnityStreamConnectionState { Stopped, Connecting, Connected, Reconnecting, Error }

    [DisallowMultipleComponent]
    public sealed class UnityStreamClient : MonoBehaviour
    {
        public event Action<UnityStreamConnectionState> ConnectionStateChanged;
        public event Action<string> ViewerConnected;
        public event Action<string> ViewerDisconnected;
        public event Action<string> Diagnostic;
        public event Action<string> RemoteControlChannelOpened;
        public event Action<string, string> RemoteControlMessageReceived;
        public event Action<string> MiniMapChannelOpened;
        public UnityStreamConnectionState ConnectionState { get; private set; } = UnityStreamConnectionState.Stopped;
        public int ConnectedViewerCount => _peers.Count;
        public int ActiveCameraCount => _cameraCaptures.Count;
        [SerializeField] private Camera secondaryTopViewCamera;
        [SerializeField] private Camera secondaryPreviewCamera;
        private int _secondaryTopViewWidth = 640;
        private int _secondaryTopViewHeight = 360;
        private int _secondaryPreviewWidth = 480;
        private int _secondaryPreviewHeight = 270;

        public void RegisterSecondaryTopViewCamera(Camera camera, int captureWidth = 640, int captureHeight = 360)
        {
            if (camera == null)
            {
                Debug.LogError("[UnityStream][EDITOR] No se pudo registrar la cámara de vista en planta: referencia nula.");
                return;
            }
            secondaryTopViewCamera = camera;
            Debug.Log("[UnityStream][EDITOR] Cámara de vista en planta registrada: " + camera.name);
            ExcludeSpecialCameraFromMultiView(camera);
            _secondaryTopViewWidth = Mathf.Clamp(captureWidth, 320, 1280);
            _secondaryTopViewHeight = Mathf.Clamp(captureHeight, 240, 720);
        }

        public void RegisterSecondaryPreviewCamera(Camera camera, int captureWidth = 480, int captureHeight = 270)
        {
            if (camera == null)
            {
                Debug.LogError("[UnityStream][EDITOR] No se pudo registrar la cámara de perspectiva: referencia nula.");
                return;
            }
            secondaryPreviewCamera = camera;
            Debug.Log("[UnityStream][EDITOR] Cámara de perspectiva registrada: " + camera.name);
            ExcludeSpecialCameraFromMultiView(camera);
            if (defaultCamera == camera)
            {
                defaultCamera = null;
                SelectAvailableDefaultCamera();
            }
            _secondaryPreviewWidth = Mathf.Clamp(captureWidth, 320, 1280);
            _secondaryPreviewHeight = Mathf.Clamp(captureHeight, 240, 720);
        }
        public float AverageFrameTimeMs { get; private set; }
        public string DeviceId => _deviceId;
        [Header("01 · SERVER CONNECTION")]
        [Tooltip("Base URL del UnityStream.Server. Usa la IP LAN si el servidor está en otro equipo.")]
        [SerializeField] private string serverBaseUrl = "http://localhost:5080";
[Tooltip("Nombre opcional que aparecerá en las consolas WPF y Windows Forms.")]
        [SerializeField] private string deviceNameOverride = "";
        [Tooltip("Intervalo para renovar la presencia del dispositivo. El servidor lo marca Offline después de 15 segundos.")]
        [SerializeField, Min(3f)] private float heartbeatIntervalSeconds = 5f;
        [Tooltip("Reconexión automática si el servidor o la red dejan de estar disponibles.")]
        [SerializeField] private bool automaticReconnection = true;
        [SerializeField, Min(1f)] private float reconnectInitialDelaySeconds = 2f;
        [SerializeField, Min(5f)] private float reconnectMaximumDelaySeconds = 30f;
        [Tooltip("Frecuencia con la que se buscan cámaras de captura disponibles. El cliente espera indefinidamente si todavía no hay ninguna activa.")]
        [SerializeField, Min(0.25f)] private float cameraRetryIntervalSeconds = 1f;

        [Header("02 · CAMERA SOURCES")]
        [Tooltip("Cámaras que podrán seleccionar individualmente los espectadores. Arrastra aquí las cámaras de la escena.")]
        [SerializeField] private List<Camera> availableCameras = new List<Camera>();
        [Tooltip("Cámara que verá inicialmente cada nuevo espectador.")]
        [SerializeField] private Camera defaultCamera;
        [Tooltip("Configuración opcional por cámara: nombre visible, habilitación y resolución de captura.")]
        [SerializeField] private List<CameraConfiguration> cameraConfigurations = new List<CameraConfiguration>();
        [Tooltip("Ancho de captura por cámara. 1280 recomendado para el perfil Performance.")]
        [SerializeField, Range(320, 1920)] private int width = 1280;
        [Tooltip("Alto de captura por cámara. 720 recomendado para el perfil Performance.")]
        [SerializeField, Range(240, 1080)] private int height = 720;

        [Header("03 · STREAMING PERFORMANCE")]
        [Tooltip("Performance: 1.5 Mbps por espectador. Balanced: 2.5 Mbps. Quality: 4 Mbps. Son límites máximos, no tasas garantizadas.")]
        [SerializeField] private StreamingProfile streamingProfile = StreamingProfile.Performance;
        [Tooltip("Máximo de espectadores simultáneos admitidos por este emisor.")]
        [SerializeField, Range(1, 32)] private int maxViewers = 10;
        [Tooltip("Reduce progresivamente el bitrate cuando el bucle de Unity detecta carga elevada.")]
        [SerializeField] private bool adaptivePerformance = true;
        [SerializeField, Range(20f, 100f)] private float adaptationSlowFrameThresholdMs = 40f;
        [SerializeField, Range(10f, 50f)] private float adaptationRecoveryFrameThresholdMs = 25f;
        [SerializeField, Range(1f, 15f)] private float adaptationIntervalSeconds = 3f;
        [SerializeField, Range(0.25f, 1f)] private float minimumAdaptiveBitrateScale = 0.5f;

        private enum StreamingProfile
        {
            Performance,
            Balanced,
            Quality
        }

        // ── Validación del Inspector y estado en ejecución ──────────────────────
        private void OnValidate()
        {
            width = Mathf.Clamp(width, 320, 1920);
            height = Mathf.Clamp(height, 240, 1080);
            heartbeatIntervalSeconds = Mathf.Clamp(heartbeatIntervalSeconds, 3f, 10f);
            reconnectInitialDelaySeconds = Mathf.Max(1f, reconnectInitialDelaySeconds);
            reconnectMaximumDelaySeconds = Mathf.Max(reconnectInitialDelaySeconds, reconnectMaximumDelaySeconds);
            maxViewers = Mathf.Clamp(maxViewers, 1, 32);
            adaptationIntervalSeconds = Mathf.Clamp(adaptationIntervalSeconds, 1f, 15f);
            minimumAdaptiveBitrateScale = Mathf.Clamp(minimumAdaptiveBitrateScale, 0.25f, 1f);
            cameraRetryIntervalSeconds = Mathf.Clamp(cameraRetryIntervalSeconds, 0.25f, 10f);

            if (availableCameras == null)
                availableCameras = new List<Camera>();

            var seen = new HashSet<Camera>();
            for (var i = availableCameras.Count - 1; i >= 0; i--)
            {
                var camera = availableCameras[i];
                if (camera == null || !seen.Add(camera))
                    availableCameras.RemoveAt(i);
            }

            availableCameras.RemoveAll(camera => camera == secondaryTopViewCamera || camera == secondaryPreviewCamera);
            if (defaultCamera == secondaryTopViewCamera || defaultCamera == secondaryPreviewCamera)
                defaultCamera = null;

            if (defaultCamera != null && !availableCameras.Contains(defaultCamera))
                availableCameras.Insert(0, defaultCamera);
            else if (defaultCamera == null && availableCameras.Count > 0)
                defaultCamera = availableCameras[0];

            if (cameraConfigurations == null) cameraConfigurations = new List<CameraConfiguration>();
            for (var i = cameraConfigurations.Count - 1; i >= 0; i--)
            {
                var config = cameraConfigurations[i];
                if (config == null || config.camera == null || !availableCameras.Contains(config.camera))
                { cameraConfigurations.RemoveAt(i); continue; }
                config.width = Mathf.Clamp(config.width, 320, 1920);
                config.height = Mathf.Clamp(config.height, 240, 1080);
                config.maxFramerate = Mathf.Clamp(config.maxFramerate, 5, 60);
                if (cameraConfigurations.FindIndex(x => x != null && x.camera == config.camera) != i)
                    cameraConfigurations.RemoveAt(i);
            }
            foreach (var camera in availableCameras)
                if (camera != null && cameraConfigurations.Find(x => x != null && x.camera == camera) == null)
                    cameraConfigurations.Add(new CameraConfiguration { camera = camera });
        }

        private readonly ConcurrentQueue<SignalMessage> _incoming = new();
        private readonly ConcurrentQueue<string> _failedPeers = new();
        private readonly ConcurrentQueue<RemoteControlPacket> _remoteControlIncoming = new();
        private readonly ConcurrentQueue<MiniMapPacket> _miniMapIncoming = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly Dictionary<string, PeerSession> _peers = new();

        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private readonly Dictionary<Camera, CameraCapture> _cameraCaptures = new();
        private string _deviceId;
        private bool _heartbeatStarted;
        private bool _connectionLoopRunning;
        private bool _manualReconnectRequested;
        private float _adaptiveBitrateScale = 1f;
        private float _adaptationElapsed;
        private float _frameTimeAccumulator;
        private int _frameTimeSamples;
        private readonly HashSet<string> _pendingViewerOffers = new();
        private float _nextCameraRetryAt;
        private float _nextCameraDiagnosticAt;

        // ── Estado público y API de control remoto ──────────────────────────────
        private void SetConnectionState(UnityStreamConnectionState state)
        {
            if (ConnectionState == state) return;
            ConnectionState = state;
            ConnectionStateChanged?.Invoke(state);
            Diagnostic?.Invoke("Estado de conexión: " + state);
        }

        public void Reconnect()
        {
            if (!isActiveAndEnabled || _cancellation == null || _cancellation.IsCancellationRequested) return;
            _manualReconnectRequested = true;
            if (_socket != null && _socket.State == WebSocketState.Open)
            {
                try { _socket.Abort(); } catch { }
                return;
            }
            if (!_connectionLoopRunning) StartCoroutine(RegisterAndConnect());
        }

        public string[] GetConnectedViewerIds() => new List<string>(_peers.Keys).ToArray();

        public Camera GetViewerCamera(string viewerId) =>
            _peers.TryGetValue(viewerId, out var session) ? session.CurrentCamera : null;

        /// <summary>Envía datos del minimapa al espectador indicado sin depender del permiso de edición.</summary>
        public bool SendMiniMapMessage(string viewerId, string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !_peers.TryGetValue(viewerId, out var session) ||
                session.MiniMapChannel == null || session.MiniMapChannel.ReadyState != RTCDataChannelState.Open)
                return false;
            try { session.MiniMapChannel.Send(json); return true; }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream][MiniMapa] No se pudo enviar datos a " + viewerId + ": " + ex.Message);
                return false;
            }
        }

        public bool SendRemoteControlMessage(string viewerId, string json)
        {
            if (string.IsNullOrWhiteSpace(json) ||
                !_peers.TryGetValue(viewerId, out var session) ||
                session.ControlChannel == null ||
                session.ControlChannel.ReadyState != RTCDataChannelState.Open)
                return false;

            try
            {
                session.ControlChannel.Send(json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Remote control send failed for " + viewerId + ": " + ex.Message);
                return false;
            }
        }

        // ── Catálogo de cámaras y selección desde el visor ──────────────────────
        public bool RegisterCamera(Camera camera, string displayName = null)
        {
            if (!IsDedicatedCaptureCamera(camera) || IsSpecialCamera(camera) || availableCameras.Contains(camera)) return false;
            availableCameras.Add(camera);
            cameraConfigurations.Add(new CameraConfiguration
            {
                camera = camera,
                displayName = displayName ?? string.Empty
            });
            RefreshCameraCatalogs();
            Diagnostic?.Invoke("Cámara registrada: " + camera.name);
            return true;
        }

        public bool UnregisterCamera(Camera camera)
        {
            if (camera == null || !availableCameras.Contains(camera) || availableCameras.Count <= 1) return false;
            var replacementDefault = defaultCamera == camera
                ? availableCameras.Find(x => x != null && x != camera && IsCameraEnabled(x))
                : defaultCamera;
            if (replacementDefault == null) return false;

            foreach (var session in _peers.Values)
                if (session.CurrentCamera == camera)
                    SelectCameraForViewer(session, GetCameraId(replacementDefault));
            foreach (var session in _peers.Values)
                if (session.CurrentCamera == camera) return false;
            ReleaseCamera(camera);
            availableCameras.Remove(camera);
            cameraConfigurations.RemoveAll(x => x == null || x.camera == camera);
            defaultCamera = replacementDefault;
            RefreshCameraCatalogs();
            Diagnostic?.Invoke("Cámara retirada: " + camera.name);
            return true;
        }

        public bool SetDefaultCamera(Camera camera)
        {
            if (camera == null || !availableCameras.Contains(camera) || !IsCameraEnabled(camera)) return false;
            defaultCamera = camera;
            return true;
        }

        public bool SetCameraEnabled(Camera camera, bool isEnabled)
        {
            if (camera == null || !availableCameras.Contains(camera)) return false;
            if (isEnabled && (!IsDedicatedCaptureCamera(camera) || !camera.gameObject.activeInHierarchy)) return false;
            var config = cameraConfigurations.Find(x => x != null && x.camera == camera);
            if (config == null)
            {
                config = new CameraConfiguration { camera = camera };
                cameraConfigurations.Add(config);
            }

            if (!isEnabled && defaultCamera == camera)
            {
                var replacementDefault = availableCameras.Find(x => x != null && x != camera && IsCameraEnabled(x));
                if (replacementDefault == null) return false;
                defaultCamera = replacementDefault;
            }

            config.enabled = isEnabled;
            if (!isEnabled)
            {
                foreach (var session in _peers.Values)
                    if (session.CurrentCamera == camera)
                        SelectCameraForViewer(session, GetCameraId(defaultCamera));
                foreach (var session in _peers.Values)
                    if (session.CurrentCamera == camera)
                    {
                        config.enabled = true;
                        return false;
                    }
            }
            RefreshCameraCatalogs();
            return true;
        }

        private void RefreshCameraCatalogs()
        {
            foreach (var viewerId in new List<string>(_peers.Keys))
                SendCameraCatalog(viewerId);
        }

        public bool SetViewerCamera(string viewerId, Camera camera)
        {
            if (string.IsNullOrWhiteSpace(viewerId) || !_peers.TryGetValue(viewerId, out var session) ||
                camera == null || !availableCameras.Contains(camera) || !IsCameraEnabled(camera)) return false;
            return SelectCameraForViewer(session, GetCameraId(camera));
        }

        public bool SetViewerQuality(string viewerId, string quality)
        {
            if (string.IsNullOrWhiteSpace(viewerId) || !_peers.TryGetValue(viewerId, out var session) ||
                !Enum.TryParse(quality, true, out StreamingProfile profile)) return false;
            session.Quality = profile;
            ApplyStreamingProfile(session.Sender, viewerId, profile);
            SendSignal(new SignalMessage { type = "quality_updated", targetId = viewerId, quality = profile.ToString() });
            return true;
        }

        public string GetDiagnosticsSummary()
        {
            var summary = new StringBuilder();
            summary.Append("State=").Append(ConnectionState)
                .Append("; Viewers=").Append(_peers.Count).Append('/').Append(maxViewers)
                .Append("; Captures=").Append(_cameraCaptures.Count)
                .Append("; AvgFrameMs=").Append(AverageFrameTimeMs.ToString("0.0"))
                .Append("; LocalBitrateScale=").Append(Mathf.RoundToInt(_adaptiveBitrateScale * 100f)).Append('%');
            foreach (var session in _peers.Values)
                summary.AppendLine().Append(session.ViewerId)
                    .Append(" | Camera=").Append(session.CurrentCamera != null ? session.CurrentCamera.name : "none")
                    .Append(" | Quality=").Append(session.Quality)
                    .Append(" | NetworkScale=").Append(Mathf.RoundToInt(session.NetworkScale * 100f)).Append('%')
                    .Append(" | NetworkSampleAge=").Append(session.LastNetworkReportAt > 0f
                        ? (Time.realtimeSinceStartup - session.LastNetworkReportAt).ToString("0") + "s" : "n/a");
            return summary.ToString();
        }

        /// <summary>
        /// Guarda la URL del servidor y el nombre visible del cliente en Config/config.ini.
        /// </summary>
        public void SaveConfiguration()
        {
            UnityStreamConfiguration.Save(serverBaseUrl, deviceNameOverride);
        }

        /// <summary>
        /// Actualiza y persiste la configuración de conexión.
        /// </summary>
        public bool UpdateConnectionConfiguration(string serverUrl, string clientName)
        {
            if (!Uri.TryCreate((serverUrl ?? string.Empty).Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                Debug.LogError("[UnityStream] La URL debe comenzar con http:// o https://.");
                return false;
            }

            serverBaseUrl = uri.ToString().TrimEnd('/');
            deviceNameOverride = (clientName ?? string.Empty).Trim();
            UnityStreamConfiguration.Save(serverBaseUrl, deviceNameOverride);
            Diagnostic?.Invoke("Configuración guardada en Config/config.ini.");
            return true;
        }

        public IEnumerator TestServerConnection(Action<bool, string> completed)
        {
            var baseUrl = (serverBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            using (var request = UnityWebRequest.Get(baseUrl + "/api/devices"))
            {
                request.timeout = 5;
                yield return request.SendWebRequest();
                var success = request.result == UnityWebRequest.Result.Success;
                var detail = success ? "Servidor accesible. HTTP " + request.responseCode :
                    "No se pudo consultar el servidor: " + request.error;
                completed?.Invoke(success, detail);
            }
        }

        // ── Ciclo de vida de Unity y registro en el servidor ────────────────────
        private void Start()
        {
            Diagnostic -= LogDiagnosticToUnityConsole;
            Diagnostic += LogDiagnosticToUnityConsole;
            Debug.Log("[UnityStream][DIAGNÓSTICO] Registro de diagnósticos activado. Busca mensajes [UnityStream][DIAGNÓSTICO] y [UnityStream][EDITOR].");
            var savedConfiguration = UnityStreamConfiguration.Load(serverBaseUrl, deviceNameOverride);
            serverBaseUrl = savedConfiguration.ServerUrl;
            deviceNameOverride = savedConfiguration.ClientName;

            if (availableCameras == null) availableCameras = new List<Camera>();
            if (cameraConfigurations == null) cameraConfigurations = new List<CameraConfiguration>();
            for (var i = availableCameras.Count - 1; i >= 0; i--)
                if (availableCameras[i] == null || IsSpecialCamera(availableCameras[i]) || availableCameras.IndexOf(availableCameras[i]) != i)
                    availableCameras.RemoveAt(i);
            if (defaultCamera != null && IsSpecialCamera(defaultCamera))
                defaultCamera = null;
            foreach (var camera in availableCameras)
                if (camera != null && cameraConfigurations.Find(x => x != null && x.camera == camera) == null)
                    cameraConfigurations.Add(new CameraConfiguration { camera = camera });
            RefreshAvailableCaptureCameras();
            SelectAvailableDefaultCamera();
            if (defaultCamera == null)
                Debug.LogWarning("[UnityStream] No hay cámaras de captura activas. El cliente permanecerá conectado y reintentará hasta detectar una UnityStreamCaptureCamera activa.");
            _deviceId = GetOrCreateDeviceId();
            _cancellation = new CancellationTokenSource();
            StartCoroutine(WebRTC.Update());
            StartCoroutine(RegisterAndConnect());
        }

        private IEnumerator RegisterAndConnect()
        {
            if (_connectionLoopRunning) yield break;
            _connectionLoopRunning = true;
            serverBaseUrl = serverBaseUrl.Trim().TrimEnd('/');
            if (!Uri.TryCreate(serverBaseUrl, UriKind.Absolute, out var serverUri) ||
                (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
            {
                Debug.LogError("[UnityStream] Server URL must use http or https.");
                SetConnectionState(UnityStreamConnectionState.Error);
                _connectionLoopRunning = false;
                yield break;
            }
var delay = Mathf.Max(1f, reconnectInitialDelaySeconds);
            var hadConnected = false;
            var builder = new UriBuilder(serverUri)
            {
                Scheme = serverUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
                Path = "/ws/signaling",
                Query = "role=publisher&deviceId=" + Uri.EscapeDataString(_deviceId)
            };

            while (_cancellation != null && !_cancellation.IsCancellationRequested)
            {
                SetConnectionState(hadConnected ? UnityStreamConnectionState.Reconnecting : UnityStreamConnectionState.Connecting);
                var register = new RegisterRequest
                {
                    deviceId = _deviceId,
                    deviceName = string.IsNullOrWhiteSpace(deviceNameOverride) ? GetDefaultDeviceName() : deviceNameOverride.Trim(),
                    applicationVersion = Application.version
                };

                using (var request = new UnityWebRequest(serverBaseUrl + "/api/devices/register", "POST"))
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(register)));
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.timeout = 8;
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning("[UnityStream] Registration failed: " + request.error);
                        if (!automaticReconnection && !_manualReconnectRequested) break;
                        _manualReconnectRequested = false;
                        yield return new WaitForSecondsRealtime(delay);
                        delay = Mathf.Min(delay * 2f, reconnectMaximumDelaySeconds);
                        continue;
                    }
                }

                if (!_heartbeatStarted)
                {
                    _heartbeatStarted = true;
                    StartCoroutine(HeartbeatLoop());
                }

                var socket = new ClientWebSocket();
                var connectTask = socket.ConnectAsync(builder.Uri, _cancellation.Token);
                while (!connectTask.IsCompleted && !_cancellation.IsCancellationRequested) yield return null;

                if (connectTask.IsFaulted || connectTask.IsCanceled || socket.State != WebSocketState.Open)
                {
                    Debug.LogWarning("[UnityStream] Signaling connection failed: " +
                        (connectTask.Exception?.GetBaseException().Message ?? "Connection cancelled."));
                    socket.Dispose();
                    if (!automaticReconnection && !_manualReconnectRequested) break;
                    _manualReconnectRequested = false;
                    yield return new WaitForSecondsRealtime(delay);
                    delay = Mathf.Min(delay * 2f, reconnectMaximumDelaySeconds);
                    continue;
                }

                _socket = socket;
                hadConnected = true;
                _manualReconnectRequested = false;
                delay = Mathf.Max(1f, reconnectInitialDelaySeconds);
                SetConnectionState(UnityStreamConnectionState.Connected);
                Debug.Log("[UnityStream] Publisher connected. DeviceId: " + _deviceId + ". Waiting for viewers.");
                _ = ReceiveLoopAsync(socket, _cancellation.Token);

                while (socket.State == WebSocketState.Open && _cancellation != null && !_cancellation.IsCancellationRequested)
                    yield return null;

                if (_cancellation == null || _cancellation.IsCancellationRequested) break;
                SetConnectionState(UnityStreamConnectionState.Reconnecting);
                foreach (var viewerId in new List<string>(_peers.Keys)) RemovePeer(viewerId);
                try { socket.Abort(); socket.Dispose(); } catch { }
                if (ReferenceEquals(_socket, socket)) _socket = null;
                if (!automaticReconnection && !_manualReconnectRequested) break;
                _manualReconnectRequested = false;
                yield return new WaitForSecondsRealtime(delay);
                delay = Mathf.Min(delay * 2f, reconnectMaximumDelaySeconds);
            }

            _connectionLoopRunning = false;
            if (_cancellation == null || _cancellation.IsCancellationRequested)
                SetConnectionState(UnityStreamConnectionState.Stopped);
            else if (!automaticReconnection)
                SetConnectionState(UnityStreamConnectionState.Error);
        }

        private IEnumerator HeartbeatLoop()
        {
            var wait = new WaitForSecondsRealtime(Mathf.Clamp(heartbeatIntervalSeconds, 3f, 10f));
            while (_cancellation != null && !_cancellation.IsCancellationRequested)
            {
                yield return wait;
                if (_cancellation == null || _cancellation.IsCancellationRequested)
                    yield break;

                using (var request = new UnityWebRequest(
                    serverBaseUrl + "/api/devices/" + Uri.EscapeDataString(_deviceId) + "/heartbeat", "POST"))
                {
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = 5;
                    yield return request.SendWebRequest();

                    if (request.result != UnityWebRequest.Result.Success)
                        Debug.LogWarning("[UnityStream] Heartbeat failed: " +
                            (request.responseCode == 404
                                ? "Device registration no longer exists on the server."
                                : request.error));
                }
            }
        }

        private void Update()
        {
            MaintainCameraAvailability();
            while (_incoming.TryDequeue(out var message))
                HandleSignal(message);
            while (_failedPeers.TryDequeue(out var failedViewerId))
                if (_peers.TryGetValue(failedViewerId, out var failedSession))
                    StartCoroutine(RecoverPeer(failedViewerId, failedSession));

            while (_remoteControlIncoming.TryDequeue(out var controlPacket))
            {
                if (!_peers.ContainsKey(controlPacket.ViewerId)) continue;
                if (controlPacket.ChannelOpened)
                    RemoteControlChannelOpened?.Invoke(controlPacket.ViewerId);
                else
                    RemoteControlMessageReceived?.Invoke(controlPacket.ViewerId, controlPacket.Json);
            }

            while (_miniMapIncoming.TryDequeue(out var miniMapPacket))
                if (_peers.ContainsKey(miniMapPacket.ViewerId) && miniMapPacket.ChannelOpened)
                    MiniMapChannelOpened?.Invoke(miniMapPacket.ViewerId);

            if (_peers.Count == 0) return;
            if (!adaptivePerformance)
            {
                if (!Mathf.Approximately(_adaptiveBitrateScale, 1f))
                {
                    _adaptiveBitrateScale = 1f;
                    foreach (var session in _peers.Values)
                        ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                }
                return;
            }
            _frameTimeAccumulator += Time.unscaledDeltaTime * 1000f;
            _frameTimeSamples++;
            _adaptationElapsed += Time.unscaledDeltaTime;
            if (_adaptationElapsed < adaptationIntervalSeconds || _frameTimeSamples == 0) return;

            var averageFrameTime = _frameTimeAccumulator / _frameTimeSamples;
            AverageFrameTimeMs = averageFrameTime;
            var previousScale = _adaptiveBitrateScale;
            if (averageFrameTime > adaptationSlowFrameThresholdMs)
                _adaptiveBitrateScale = Mathf.Max(minimumAdaptiveBitrateScale, _adaptiveBitrateScale - 0.1f);
            else if (averageFrameTime < adaptationRecoveryFrameThresholdMs)
                _adaptiveBitrateScale = Mathf.Min(1f, _adaptiveBitrateScale + 0.05f);

            if (!Mathf.Approximately(previousScale, _adaptiveBitrateScale))
            {
                foreach (var session in _peers.Values)
                    ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                Diagnostic?.Invoke("Bitrate adaptativo: " + Mathf.RoundToInt(_adaptiveBitrateScale * 100f) + "%; frame time: " + averageFrameTime.ToString("0.0") + " ms");
            }
            _adaptationElapsed = 0f;
            _frameTimeAccumulator = 0f;
            _frameTimeSamples = 0;
        }

        // ── Señalización entrante y comandos del visor ──────────────────────────
        private void HandleSignal(SignalMessage message)
        {
            switch (message.type)
            {
                case "hello":
                    Debug.Log("[UnityStream] Signaling session ready.");
                    break;

                case "controller_connected":
                {
                    var controllerId = !string.IsNullOrWhiteSpace(message.controllerId) ? message.controllerId : message.from;
                    if (!string.IsNullOrWhiteSpace(controllerId))
                        SendCommandCatalog(controllerId);
                    break;
                }

                case "viewer_connected":
                    if (!string.IsNullOrWhiteSpace(message.viewerId) && !_peers.ContainsKey(message.viewerId))
                    {
                        if (_peers.Count >= maxViewers)
                            SendSignal(new SignalMessage { type = "viewer_rejected", targetId = message.viewerId, message = "El emisor alcanzó el límite de " + maxViewers + " espectadores." });
                        else
                            StartCoroutine(CreateOffer(message.viewerId, 0, message.canEdit));
                    }
                    break;

                case "viewer_promoted":
                    if (!string.IsNullOrWhiteSpace(message.viewerId) && message.canEdit)
                    {
                        _pendingViewerOffers.Remove(message.viewerId);
                        RemovePeer(message.viewerId);
                        StartCoroutine(CreateOffer(message.viewerId, 0, true));
                    }
                    break;

                case "answer":
                    if (!string.IsNullOrWhiteSpace(message.from) &&
                        _peers.TryGetValue(message.from, out var answerPeer))
                        StartCoroutine(ApplyAnswer(answerPeer, message.sdp));
                    break;

                case "ice":
                    if (!string.IsNullOrWhiteSpace(message.from) &&
                        _peers.TryGetValue(message.from, out var icePeer))
                    {
                        if (!icePeer.RemoteDescriptionSet)
                            icePeer.PendingIce.Enqueue(message);
                        else
                            AddRemoteIce(icePeer, message);
                    }
                    break;

                case "viewer_disconnected":
                    if (!string.IsNullOrWhiteSpace(message.viewerId))
                    {
                        _pendingViewerOffers.Remove(message.viewerId);
                        RemovePeer(message.viewerId);
                    }
                    break;
                case "main_video_pause":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var pausingMainVideoPeer))
                        PauseMainVideo(pausingMainVideoPeer);
                    break;

                case "main_video_resume":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var resumingMainVideoPeer))
                        ResumeMainVideo(resumingMainVideoPeer);
                    break;

                case "pause_stream":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var pausingPeer))
                        PauseViewerStream(pausingPeer);
                    break;

                case "resume_stream":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var resumingPeer))
                        ResumeViewerStream(resumingPeer);
                    break;

                case "top_view_pause":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var pausingTopViewPeer))
                        PauseTopView(pausingTopViewPeer);
                    break;

                case "top_view_resume":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var resumingTopViewPeer))
                        ResumeTopView(resumingTopViewPeer);
                    break;

                case "preview_pause":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var pausingPreviewPeer))
                        PausePreview(pausingPreviewPeer);
                    break;

                case "preview_resume":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var resumingPreviewPeer))
                        ResumePreview(resumingPreviewPeer);
                    break;

                case "select_camera":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var selectingPeer))
                        SelectCameraForViewer(selectingPeer, message.cameraId);
                    break;

                case "set_quality":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var qualityPeer) &&
                        Enum.TryParse(message.quality, true, out StreamingProfile requestedQuality))
                    {
                        qualityPeer.Quality = requestedQuality;
                        ApplyStreamingProfile(qualityPeer.Sender, qualityPeer.ViewerId, requestedQuality);
                        SendSignal(new SignalMessage { type = "quality_updated", targetId = qualityPeer.ViewerId, quality = requestedQuality.ToString() });
                    }
                    break;

                case "refresh_command_catalog":
                    if (!string.IsNullOrWhiteSpace(message.from))
                    {
                        Debug.Log("[UnityStream][COMMANDS] Solicitud de actualización de catálogo recibida desde la web: " + message.from);
                        SendCommandCatalog(message.from);
                    }
                    break;

                case "command":
                    Debug.Log("[UnityStream][COMMANDS] Comando recibido desde la web: " + message.commandName);
                    HandleRemoteCommand(message);
                    break;

                case "network_quality":
                    if (!string.IsNullOrWhiteSpace(message.from) && _peers.TryGetValue(message.from, out var networkPeer))
                    {
                        // Ignorar muestras no válidas y aplicar histéresis para evitar cambios bruscos de bitrate.
                        if (float.IsNaN(message.lossPercent) || float.IsInfinity(message.lossPercent) ||
                            float.IsNaN(message.rttMs) || float.IsInfinity(message.rttMs) ||
                            message.lossPercent < 0f || message.rttMs < 0f)
                            break;

                        networkPeer.LastNetworkReportAt = Time.realtimeSinceStartup;
                        var previous = networkPeer.NetworkScale;
                        var severeNetwork = message.lossPercent >= 8f || message.rttMs >= 500f;
                        var poorNetwork = message.lossPercent >= 2.5f || message.rttMs >= 220f;
                        var goodNetwork = message.lossPercent <= 0.5f && message.rttMs > 0f && message.rttMs <= 110f;

                        if (severeNetwork)
                        {
                            networkPeer.PoorNetworkSamples = 2;
                            networkPeer.GoodNetworkSamples = 0;
                            networkPeer.NetworkScale = Mathf.Max(0.35f, networkPeer.NetworkScale - 0.2f);
                        }
                        else if (poorNetwork)
                        {
                            networkPeer.PoorNetworkSamples++;
                            networkPeer.GoodNetworkSamples = 0;
                            if (networkPeer.PoorNetworkSamples >= 2)
                            {
                                networkPeer.NetworkScale = Mathf.Max(0.35f, networkPeer.NetworkScale - 0.1f);
                                networkPeer.PoorNetworkSamples = 0;
                            }
                        }
                        else if (goodNetwork)
                        {
                            networkPeer.GoodNetworkSamples++;
                            networkPeer.PoorNetworkSamples = 0;
                            if (networkPeer.GoodNetworkSamples >= 3)
                            {
                                networkPeer.NetworkScale = Mathf.Min(1f, networkPeer.NetworkScale + 0.05f);
                                networkPeer.GoodNetworkSamples = 0;
                            }
                        }
                        else
                        {
                            networkPeer.PoorNetworkSamples = 0;
                            networkPeer.GoodNetworkSamples = 0;
                        }

                        if (!Mathf.Approximately(previous, networkPeer.NetworkScale))
                        {
                            ApplyStreamingProfile(networkPeer.Sender, networkPeer.ViewerId, networkPeer.Quality);
                            Diagnostic?.Invoke("Adaptación de red " + networkPeer.ViewerId + ": " + Mathf.RoundToInt(networkPeer.NetworkScale * 100f) + "% (RTT " + message.rttMs.ToString("0") + " ms, pérdida " + message.lossPercent.ToString("0.0") + "%)");
                        }
                    }
                    break;

                case "error":
                    Debug.LogWarning("[UnityStream] Signaling error: " + message.message);
                    break;
            }
        }

        // ── Ciclo de vida compartido de las capturas de cámara ──────────────────
        private CameraCapture AcquireCamera(Camera camera)
        {
            if (!IsCameraEnabled(camera))
                throw new InvalidOperationException("La cámara debe ser una UnityStreamCaptureCamera activa, sin tag MainCamera ni AudioListener.");

            if (!_cameraCaptures.TryGetValue(camera, out var capture))
            {
                GetCaptureDimensions(camera, out var captureWidth, out var captureHeight);
                var previousTarget = camera.targetTexture;
                camera.enabled = true;
                try
                {
                    var track = camera.CaptureStreamTrack(captureWidth, captureHeight);
                    capture = new CameraCapture(camera, previousTarget, track);
                    _cameraCaptures.Add(camera, capture);
                }
                catch
                {
                    camera.targetTexture = previousTarget;
                    camera.enabled = false;
                    throw;
                }
                Debug.Log("[UnityStream] Isolated capture created: " + camera.name);
            }
            capture.Users++;
            return capture;
        }

        private void ReleaseCamera(Camera camera)
        {
            if (camera == null || !_cameraCaptures.TryGetValue(camera, out var capture)) return;
            capture.Users = Math.Max(0, capture.Users - 1);
            if (capture.Users > 0) return;
            capture.Track?.Dispose();
            if (capture.Camera != null)
            {
                capture.Camera.targetTexture = capture.PreviousTarget;
                capture.Camera.enabled = false;
            }
            _cameraCaptures.Remove(camera);
        }

        private string GetCameraId(Camera camera)
        {
            var index = availableCameras.IndexOf(camera);
            return index >= 0 ? "camera_" + index : string.Empty;
        }

        private Camera ResolveCamera(string cameraId)
        {
            if (string.IsNullOrWhiteSpace(cameraId) || !cameraId.StartsWith("camera_", StringComparison.Ordinal))
                return IsCameraEnabled(defaultCamera) ? defaultCamera : null;
            if (int.TryParse(cameraId.Substring(7), out var index) &&
                index >= 0 && index < availableCameras.Count && IsCameraEnabled(availableCameras[index]))
                return availableCameras[index];
            return null;
        }

        private bool IsSpecialCamera(Camera camera) =>
            camera != null && (camera == secondaryTopViewCamera || camera == secondaryPreviewCamera);

        private void ExcludeSpecialCameraFromMultiView(Camera camera)
        {
            if (camera == null) return;
            if (availableCameras != null) availableCameras.Remove(camera);
            if (cameraConfigurations != null)
                cameraConfigurations.RemoveAll(config => config == null || config.camera == camera);
            if (defaultCamera == camera)
            {
                defaultCamera = null;
                SelectAvailableDefaultCamera();
            }
            RefreshCameraCatalogs();
        }

        private static bool IsDedicatedCaptureCamera(Camera camera) =>
            camera != null &&
            camera.GetComponent<UnityStreamCaptureCamera>() != null &&
            !camera.CompareTag("MainCamera") &&
            camera.GetComponent<AudioListener>() == null;

        // ── Disponibilidad de cámaras y configuración de captura ────────────────
        private void RefreshAvailableCaptureCameras()
        {
            if (availableCameras == null) availableCameras = new List<Camera>();
            if (cameraConfigurations == null) cameraConfigurations = new List<CameraConfiguration>();

            // Las cámaras auxiliares del editor nunca forman parte del catálogo multicámara.
            availableCameras.RemoveAll(IsSpecialCamera);
            cameraConfigurations.RemoveAll(config => config == null || IsSpecialCamera(config.camera));
            if (IsSpecialCamera(defaultCamera)) defaultCamera = null;

            // Detectar cámaras marcadas para captura aunque sus objetos estén inicialmente inactivos.
            // Las cámaras normales de juego nunca se agregan a este catálogo.
            var captureMarkers = FindObjectsOfType<UnityStreamCaptureCamera>(true);
            foreach (var marker in captureMarkers)
            {
                if (marker == null) continue;
                var camera = marker.GetComponent<Camera>();
                if (!IsDedicatedCaptureCamera(camera) || IsSpecialCamera(camera) || availableCameras.Contains(camera)) continue;

                availableCameras.Add(camera);
                cameraConfigurations.Add(new CameraConfiguration { camera = camera });
                Diagnostic?.Invoke("Cámara de captura detectada: " + camera.name);
            }
        }

        private void SelectAvailableDefaultCamera()
        {
            if (!IsSpecialCamera(defaultCamera) && IsCameraEnabled(defaultCamera) && availableCameras.Contains(defaultCamera))
                return;

            defaultCamera = GetAvailableCaptureCamera();
        }

        private Camera GetAvailableCaptureCamera()
        {
            if (!IsSpecialCamera(defaultCamera) && IsCameraEnabled(defaultCamera) && availableCameras.Contains(defaultCamera))
                return defaultCamera;

            return availableCameras != null ? availableCameras.Find(camera => !IsSpecialCamera(camera) && IsCameraEnabled(camera)) : null;
        }

        private void MaintainCameraAvailability()
        {
            if (Time.realtimeSinceStartup < _nextCameraRetryAt)
                return;

            _nextCameraRetryAt = Time.realtimeSinceStartup + Mathf.Clamp(cameraRetryIntervalSeconds, 0.25f, 10f);
            RefreshAvailableCaptureCameras();
            SelectAvailableDefaultCamera();

            var availableCamera = GetAvailableCaptureCamera();
            foreach (var session in _peers.Values)
            {
                if (session.IsPaused || session.Sender == null)
                    continue;

                if (session.CurrentCamera != null && IsCameraEnabled(session.CurrentCamera))
                    continue;

                if (session.CurrentCamera != null)
                {
                    var lostCamera = session.CurrentCamera;
                    try
                    {
                        if (session.Sender.ReplaceTrack(null))
                            Diagnostic?.Invoke("Pista de vídeo retirada para " + session.ViewerId + ".");
                        else
                            Diagnostic?.Invoke("No se pudo retirar la pista de vídeo de " + session.ViewerId + "; se notificará igualmente la interrupción.");
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[UnityStream] No se pudo retirar la pista de " + session.ViewerId + ": " + ex.Message);
                    }

                    ReleaseCamera(lostCamera);
                    session.CurrentCamera = null;
                    session.WaitingForCamera = true;
                    SendSignal(new SignalMessage { type = "camera_unavailable", targetId = session.ViewerId, message = "La transmisión de vídeo se detuvo porque la cámara dejó de estar activa. Esperando recuperación…" });
                    Diagnostic?.Invoke("Transmisión de vídeo detenida para " + session.ViewerId + ": cámara inactiva.");
                }

                if (availableCamera == null)
                {
                    if (!session.WaitingForCamera)
                        Diagnostic?.Invoke("Sin cámara activa para " + session.ViewerId + ". Reintentando...");
                    session.WaitingForCamera = true;
                    continue;
                }

                CameraCapture capture = null;
                try
                {
                    capture = AcquireCamera(availableCamera);
                    if (!session.Sender.ReplaceTrack(capture.Track))
                    {
                        ReleaseCamera(availableCamera);
                        continue;
                    }

                    session.CurrentCamera = availableCamera;
                    session.WaitingForCamera = false;
                    ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                    SendSignal(new SignalMessage { type = "camera_available", targetId = session.ViewerId, cameraId = GetCameraId(availableCamera), message = "La cámara volvió a estar activa. Transmisión de vídeo reanudada." });
                    SendSignal(new SignalMessage
                    {
                        type = "camera_selected",
                        targetId = session.ViewerId,
                        cameraId = GetCameraId(availableCamera)
                    });
                    Diagnostic?.Invoke("Cámara activa recuperada para " + session.ViewerId + ": " + availableCamera.name);
                }
                catch (Exception ex)
                {
                    if (capture != null) ReleaseCamera(availableCamera);
                    session.WaitingForCamera = true;
                    Debug.LogWarning("[UnityStream] Reintento de cámara para " + session.ViewerId + " fallido: " + ex.Message);
                }
            }
        }

        private bool IsCameraEnabled(Camera camera)
        {
            // Las cámaras de captura permanecen desactivadas cuando no se utilizan. Su componente Camera
            // solo se activa mientras una captura WebRTC las tiene reservadas.
            if (!IsDedicatedCaptureCamera(camera) || !camera.gameObject.activeInHierarchy) return false;
            var config = cameraConfigurations.Find(x => x != null && x.camera == camera);
            return config == null || config.enabled;
        }

        private void GetCaptureDimensions(Camera camera, out int captureWidth, out int captureHeight)
        {
            if (camera != null && camera == secondaryTopViewCamera)
            {
                captureWidth = _secondaryTopViewWidth;
                captureHeight = _secondaryTopViewHeight;
                return;
            }
            if (camera != null && camera == secondaryPreviewCamera)
            {
                captureWidth = _secondaryPreviewWidth;
                captureHeight = _secondaryPreviewHeight;
                return;
            }
            var config = cameraConfigurations.Find(x => x != null && x.camera == camera);
            captureWidth = config != null ? config.width : width;
            captureHeight = config != null ? config.height : height;
        }

        private CameraInfo[] BuildCameraCatalog()
        {
            var result = new List<CameraInfo>();
            for (var i = 0; i < availableCameras.Count; i++)
            {
                var camera = availableCameras[i];
                if (camera == null || !IsCameraEnabled(camera)) continue;
                var config = cameraConfigurations.Find(x => x != null && x.camera == camera);
                result.Add(new CameraInfo { id = "camera_" + i, name = config != null && !string.IsNullOrWhiteSpace(config.displayName) ? config.displayName : camera.name });
            }
            return result.ToArray();
        }

        private void SendCameraCatalog(string viewerId)
        {
            SendSignal(new SignalMessage
            {
                type = "camera_catalog",
                targetId = viewerId,
                cameras = BuildCameraCatalog(),
                cameraId = _peers.TryGetValue(viewerId, out var session)
                    ? GetCameraId(session.CurrentCamera)
                    : GetCameraId(defaultCamera),
                quality = _peers.TryGetValue(viewerId, out var qualitySession)
                    ? qualitySession.Quality.ToString()
                    : streamingProfile.ToString(),
                topViewMid = _peers.TryGetValue(viewerId, out var topMidSession) ? topMidSession.TopViewMid : -1,
                previewMid = _peers.TryGetValue(viewerId, out var previewMidSession) ? previewMidSession.PreviewMid : -1,
            });
        }

        // ── Controles de las transmisiones de cámaras auxiliares ────────────────
        private bool PauseTopView(PeerSession session)
        {
            if (session == null || session.TopViewPaused || session.IsPaused) return true;
            try
            {
                if (session.TopViewSender == null || !session.TopViewSender.ReplaceTrack(null))
                {
                    Diagnostic?.Invoke("No se pudo detener la vista de planta para " + session.ViewerId);
                    return false;
                }

                ReleaseCamera(session.TopViewCamera);
                session.TopViewPaused = true;
                Diagnostic?.Invoke("Vista de planta pausada para " + session.ViewerId + "; captura y envío liberados.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not pause top view for " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool ResumeTopView(PeerSession session)
        {
            if (session == null || !session.TopViewPaused || session.IsPaused) return true;
            if (session.TopViewCamera == null || !IsCameraEnabled(session.TopViewCamera))
            {
                Diagnostic?.Invoke("No se puede reanudar la vista de planta para " + session.ViewerId + ": cámara no disponible.");
                return false;
            }

            try
            {
                var capture = AcquireCamera(session.TopViewCamera);
                if (session.TopViewSender == null || !session.TopViewSender.ReplaceTrack(capture.Track))
                {
                    ReleaseCamera(session.TopViewCamera);
                    Diagnostic?.Invoke("No se pudo reanudar la vista de planta para " + session.ViewerId);
                    return false;
                }

                session.TopViewPaused = false;
                Diagnostic?.Invoke("Vista de planta reanudada para " + session.ViewerId + ".");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not resume top view for " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool PausePreview(PeerSession session)
        {
            if (session == null || session.PreviewPaused || session.IsPaused) return true;
            try
            {
                if (session.PreviewSender == null || !session.PreviewSender.ReplaceTrack(null)) return false;
                ReleaseCamera(session.PreviewCamera);
                session.PreviewPaused = true;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not pause object preview for " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool ResumePreview(PeerSession session)
        {
            if (session == null || !session.PreviewPaused || session.IsPaused) return true;
            if (session.PreviewSender == null)
            {
                Diagnostic?.Invoke("No se puede iniciar la vista cercana para " + session.ViewerId +
                    ": la pista WebRTC de perspectiva no fue negociada al conectar. Reconecta el visor.");
                return false;
            }
            if (session.PreviewCamera == null || !IsCameraEnabled(session.PreviewCamera))
            {
                Diagnostic?.Invoke("No se puede iniciar la vista cercana para " + session.ViewerId +
                    ": cámara de perspectiva no disponible, sin UnityStreamCaptureCamera o deshabilitada.");
                return false;
            }
            try
            {
                var capture = AcquireCamera(session.PreviewCamera);
                if (!session.PreviewSender.ReplaceTrack(capture.Track))
                {
                    ReleaseCamera(session.PreviewCamera);
                    Diagnostic?.Invoke("El emisor WebRTC rechazó la pista de la cámara cercana para " + session.ViewerId + ".");
                    return false;
                }
                session.PreviewPaused = false;
                Diagnostic?.Invoke("Vista cercana del objeto reanudada para " + session.ViewerId +
                    "; cámara=" + session.PreviewCamera.name + ".");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not resume object preview for " + session.ViewerId + ": " + ex.Message);
                Diagnostic?.Invoke("Error al activar la cámara cercana: " + ex.Message);
                return false;
            }
        }

        private bool PauseMainVideo(PeerSession session)
        {
            if (session == null || session.MainVideoPaused) return true;
            if (session.IsPaused) { session.MainVideoPaused = true; return true; }
            try
            {
                if (session.Sender == null || !session.Sender.ReplaceTrack(null))
                {
                    Diagnostic?.Invoke("No se pudo detener la cámara principal para " + session.ViewerId);
                    return false;
                }
                ReleaseCamera(session.CurrentCamera);
                session.MainVideoPaused = true;
                Diagnostic?.Invoke("Cámara principal pausada para " + session.ViewerId + "; vista en planta activa.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not pause main video for " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool ResumeMainVideo(PeerSession session)
        {
            if (session == null || !session.MainVideoPaused) return true;
            if (session.IsPaused) { session.MainVideoPaused = false; return true; }
            if (!IsCameraEnabled(session.CurrentCamera))
            {
                Diagnostic?.Invoke("No se puede reanudar la cámara principal para " + session.ViewerId + ": cámara no disponible.");
                return false;
            }
            try
            {
                var capture = AcquireCamera(session.CurrentCamera);
                if (session.Sender == null || !session.Sender.ReplaceTrack(capture.Track))
                {
                    ReleaseCamera(session.CurrentCamera);
                    Diagnostic?.Invoke("No se pudo reanudar la cámara principal para " + session.ViewerId);
                    return false;
                }
                session.MainVideoPaused = false;
                ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                Diagnostic?.Invoke("Cámara principal reanudada para " + session.ViewerId + ".");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not resume main video for " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool PauseViewerStream(PeerSession session)
        {
            if (session == null || session.IsPaused) return true;
            try
            {
                if (session.Sender == null || !session.Sender.ReplaceTrack(null))
                {
                    Diagnostic?.Invoke("No se pudo pausar el vídeo para " + session.ViewerId);
                    return false;
                }
                if (!session.TopViewPaused)
                {
                    if (session.TopViewSender != null) session.TopViewSender.ReplaceTrack(null);
                    ReleaseCamera(session.TopViewCamera);
                    session.TopViewPaused = true;
                }
                if (!session.PreviewPaused)
                {
                    if (session.PreviewSender != null) session.PreviewSender.ReplaceTrack(null);
                    ReleaseCamera(session.PreviewCamera);
                    session.PreviewPaused = true;
                }
                ReleaseCamera(session.CurrentCamera);
                session.IsPaused = true;
                Diagnostic?.Invoke("Vídeo pausado para " + session.ViewerId + "; conexión WebRTC conservada.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not pause viewer " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        private bool ResumeViewerStream(PeerSession session)
        {
            if (session == null || !session.IsPaused) return true;
            CameraCapture capture = null;
            try
            {
                if (!session.MainVideoPaused && !IsCameraEnabled(session.CurrentCamera))
                {
                    Diagnostic?.Invoke("No se puede reanudar " + session.ViewerId + ": su cámara seleccionada ya no está disponible.");
                    return false;
                }
                if (!session.MainVideoPaused)
                {
                    capture = AcquireCamera(session.CurrentCamera);
                    if (session.Sender == null || !session.Sender.ReplaceTrack(capture.Track))
                    {
                        ReleaseCamera(session.CurrentCamera);
                        Diagnostic?.Invoke("No se pudo reanudar el vídeo para " + session.ViewerId);
                        return false;
                    }
                }
                if (!session.TopViewPaused && session.TopViewCamera != null && IsCameraEnabled(session.TopViewCamera))
                {
                    var topCapture = AcquireCamera(session.TopViewCamera);
                    if (session.TopViewSender == null || !session.TopViewSender.ReplaceTrack(topCapture.Track))
                    {
                        ReleaseCamera(session.TopViewCamera);
                        session.Sender.ReplaceTrack(null);
                        ReleaseCamera(session.CurrentCamera);
                        Diagnostic?.Invoke("No se pudo reanudar la vista de planta para " + session.ViewerId);
                        return false;
                    }
                }
                session.IsPaused = false;
                ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                Diagnostic?.Invoke("Vídeo reanudado para " + session.ViewerId);
                return true;
            }
            catch (Exception ex)
            {
                if (capture != null) ReleaseCamera(session.CurrentCamera);
                Debug.LogWarning("[UnityStream] Could not resume viewer " + session.ViewerId + ": " + ex.Message);
                return false;
            }
        }

        // ── Selección de transmisión multimedia por espectador ─────────────────
        private bool SelectCameraForViewer(PeerSession session, string cameraId)
        {
            var camera = ResolveCamera(cameraId);
            if (camera == null)
            {
                SendSignal(new SignalMessage
                {
                    type = "camera_error",
                    targetId = session.ViewerId,
                    message = "La cámara solicitada no está disponible."
                });
                return false;
            }
            if (session.CurrentCamera == camera) return true;
            if (session.IsPaused || session.MainVideoPaused)
            {
                session.CurrentCamera = camera;
                SendSignal(new SignalMessage { type = "camera_selected", targetId = session.ViewerId, cameraId = cameraId });
                Diagnostic?.Invoke("Cámara seleccionada mientras el vídeo está pausado para " + session.ViewerId);
                return true;
            }

            var acquiredCamera = false;
            try
            {
                var nextCapture = AcquireCamera(camera);
                acquiredCamera = true;
                if (!session.Sender.ReplaceTrack(nextCapture.Track))
                {
                    ReleaseCamera(camera);
                    acquiredCamera = false;
                    SendSignal(new SignalMessage
                    {
                        type = "camera_error",
                        targetId = session.ViewerId,
                        message = "No se pudo cambiar la cámara en esta conexión."
                    });
                    return false;
                }

                var previousCamera = session.CurrentCamera;
                session.CurrentCamera = camera;
                acquiredCamera = false;
                ReleaseCamera(previousCamera);
                ApplyStreamingProfile(session.Sender, session.ViewerId, session.Quality);
                SendSignal(new SignalMessage { type = "camera_selected", targetId = session.ViewerId, cameraId = cameraId });
                return true;
            }
            catch (Exception ex)
            {
                if (acquiredCamera)
                    ReleaseCamera(camera);
                SendSignal(new SignalMessage { type = "camera_error", targetId = session.ViewerId, message = ex.Message });
                Debug.LogWarning("[UnityStream] Camera switch failed: " + ex.Message);
                return false;
            }
        }

        // ── Negociación de conexiones WebRTC ────────────────────────────────────
        private IEnumerator CreateOffer(string viewerId, int recoveryAttempts = 0, bool canEdit = false)
        {
            if (_peers.ContainsKey(viewerId) || !_pendingViewerOffers.Add(viewerId))
                yield break;

            Camera initialCamera = null;
            while (_cancellation != null && !_cancellation.IsCancellationRequested &&
                   _pendingViewerOffers.Contains(viewerId) && initialCamera == null)
            {
                RefreshAvailableCaptureCameras();
                SelectAvailableDefaultCamera();
                initialCamera = GetAvailableCaptureCamera();
                if (initialCamera == null)
                {
                    if (Time.realtimeSinceStartup >= _nextCameraDiagnosticAt)
                    {
                        Diagnostic?.Invoke("Esperando una cámara UnityStreamCaptureCamera activa. Se reintentará automáticamente.");
                        _nextCameraDiagnosticAt = Time.realtimeSinceStartup + Mathf.Max(2f, cameraRetryIntervalSeconds * 3f);
                    }
                    yield return new WaitForSecondsRealtime(cameraRetryIntervalSeconds);
                }
            }

            // El editor remoto puede registrar sus cámaras auxiliares desde Start().
            // Esperamos brevemente para no negociar una oferta incompleta sólo con la cámara principal.
            var auxiliaryCameraDeadline = Time.realtimeSinceStartup + 5f;
            while ((secondaryTopViewCamera == null || (canEdit && secondaryPreviewCamera == null)) && _cancellation != null &&
                   !_cancellation.IsCancellationRequested && _pendingViewerOffers.Contains(viewerId) &&
                   Time.realtimeSinceStartup < auxiliaryCameraDeadline)
                yield return null;

            _pendingViewerOffers.Remove(viewerId);
            if (initialCamera == null || _cancellation == null || _cancellation.IsCancellationRequested ||
                _peers.ContainsKey(viewerId))
                yield break;

            if (secondaryTopViewCamera == null)
                Diagnostic?.Invoke("No se registró la cámara de vista en planta para " + viewerId + ". La vista de planta no estará disponible.");
            if (canEdit && secondaryPreviewCamera == null)
                Diagnostic?.Invoke("No se registró la cámara de perspectiva para " + viewerId + ". La vista cercana no podrá transmitirse.");
            defaultCamera = initialCamera;
            RTCConfiguration configuration = default;
            configuration.iceServers = Array.Empty<RTCIceServer>();
            RTCPeerConnection peer;
            try
            {
                peer = new RTCPeerConnection(ref configuration);
            }
            catch (Exception ex)
            {
                Debug.LogError("[UnityStream] Could not create peer for " + viewerId + ": " + ex.Message);
                yield break;
            }

            var session = new PeerSession(viewerId, peer) { CurrentCamera = initialCamera, Quality = streamingProfile, RecoveryAttempts = recoveryAttempts, CanEdit = canEdit };
            _peers.Add(viewerId, session);

            // Canal exclusivo del minimapa, disponible para todos los espectadores.
            try
            {
                session.MiniMapChannel = peer.CreateDataChannel("unitystream-minimap");
                session.MiniMapChannel.OnOpen = () =>
                    _miniMapIncoming.Enqueue(new MiniMapPacket(viewerId, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream][MiniMapa] No se pudo crear el canal para " + viewerId + ": " + ex.Message);
            }

            if (canEdit)
            {
                try
                {
                    session.ControlChannel = peer.CreateDataChannel("unitystream-scene-control");
                    session.ControlChannel.OnOpen = () =>
                        _remoteControlIncoming.Enqueue(new RemoteControlPacket(viewerId, null, true));
                    session.ControlChannel.OnMessage = bytes =>
                        _remoteControlIncoming.Enqueue(new RemoteControlPacket(viewerId, Encoding.UTF8.GetString(bytes), false));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[UnityStream] Could not create remote control channel for " + viewerId + ": " + ex.Message);
                }
            }

            peer.OnIceCandidate = candidate =>
            {
                if (candidate == null)
                    return;

                SendSignal(new SignalMessage
                {
                    type = "ice",
                    targetId = viewerId,
                    candidate = candidate.Candidate,
                    sdpMid = candidate.SdpMid,
                    sdpMLineIndex = candidate.SdpMLineIndex ?? 0
                });
            };

            RTCSessionDescriptionAsyncOperation offerOperation;
            try
            {
                var initialCapture = AcquireCamera(initialCamera);
                var sender = peer.AddTrack(initialCapture.Track);
                session.Sender = sender;
                ApplyStreamingProfile(sender, viewerId, session.Quality);
                var nextCameraMid = 1;

                if (secondaryTopViewCamera != null && secondaryTopViewCamera != initialCamera && IsCameraEnabled(secondaryTopViewCamera))
                {
                    var topCapture = AcquireCamera(secondaryTopViewCamera);
                    session.TopViewSender = peer.AddTrack(topCapture.Track);
                    session.TopViewMid = nextCameraMid++;

                    session.TopViewCamera = secondaryTopViewCamera;
                    if (!session.TopViewSender.ReplaceTrack(null))
                        throw new InvalidOperationException("No se pudo inicializar la vista de planta en pausa.");
                    ReleaseCamera(session.TopViewCamera);
                    session.TopViewPaused = true;
                    Diagnostic?.Invoke("Vista de planta preparada en pausa para " + viewerId + ".");
                }

                // La cámara cercana es una pista independiente: no debe depender de que
                // la cámara de planta esté disponible para poder negociarse por WebRTC.
                if (canEdit && secondaryPreviewCamera != null &&
                    secondaryPreviewCamera != initialCamera && secondaryPreviewCamera != secondaryTopViewCamera &&
                    IsCameraEnabled(secondaryPreviewCamera))
                {
                    // Reservar explícitamente una sección m=video para la cámara cercana.
                    // AddTransceiver(TrackKind.Video) crea el m-line antes de la oferta,
                    // incluso cuando la captura permanece pausada y todavía no hay Track asociado.
                    var previewTransceiver = peer.AddTransceiver(TrackKind.Video);
                    if (previewTransceiver == null || previewTransceiver.Sender == null)
                        throw new InvalidOperationException("No se pudo crear el transceiver WebRTC de la cámara cercana.");

                    previewTransceiver.Direction = RTCRtpTransceiverDirection.SendOnly;
                    session.PreviewSender = previewTransceiver.Sender;
                    session.PreviewMid = nextCameraMid++;

                    session.PreviewCamera = secondaryPreviewCamera;
                    session.PreviewPaused = true;
                    Diagnostic?.Invoke("Transceiver de cámara de perspectiva reservado en modo SendOnly para " + viewerId +
                        " (" + _secondaryPreviewWidth + "x" + _secondaryPreviewHeight + "). La captura se iniciará al abrir la vista cercana.");
                }
                else if (canEdit)
                {
                    Diagnostic?.Invoke("No se pudo negociar la cámara cercana para " + viewerId +
                        ". Registrada=" + (secondaryPreviewCamera != null) +
                        "; activa=" + IsCameraEnabled(secondaryPreviewCamera) +
                        "; coincide con principal=" + (secondaryPreviewCamera == initialCamera) +
                        "; coincide con planta=" + (secondaryPreviewCamera == secondaryTopViewCamera) + ".");
                }

                // Sincronizar los fotogramas de vídeo WebRTC con el ciclo de actualización de Unity
                // después de conectar ICE para evitar colas de fotogramas y latencia innecesarias.
                peer.OnIceConnectionChange = state =>
                {
                    if (state == RTCIceConnectionState.Connected || state == RTCIceConnectionState.Completed)
                    {
                        session.IceFailed = false;
                        session.RecoveryQueued = false;
                        session.RecoveryAttempts = 0;
                        try { sender.SyncApplicationFramerate = true; }
                        catch (Exception ex)
                        {
                            Debug.LogWarning("[UnityStream] Could not synchronize sender framerate for " +
                                viewerId + ": " + ex.Message);
                        }
                        Diagnostic?.Invoke("ICE conectado para " + viewerId);
                    }
                    else if (state == RTCIceConnectionState.Failed)
                    {
                        session.IceFailed = true;
                        if (!session.RecoveryQueued)
                        {
                            session.RecoveryQueued = true;
                            _failedPeers.Enqueue(viewerId);
                        }
                        Diagnostic?.Invoke("ICE falló para " + viewerId + "; recuperación programada.");
                    }
                };

                offerOperation = peer.CreateOffer();
            }
            catch (Exception ex)
            {
                Debug.LogError("[UnityStream] Could not start offer creation for " + viewerId + ": " + ex.Message);
                RemovePeer(viewerId);
                yield break;
            }

            // Las corrutinas de Unity no pueden ejecutar yield dentro de un bloque try que tenga catch.
            yield return offerOperation;

            if (!IsCurrentPeer(viewerId, session))
                yield break;

            if (offerOperation.IsError)
            {
                Debug.LogError("[UnityStream] CreateOffer failed for " + viewerId + ": " + offerOperation.Error.message);
                RemovePeer(viewerId);
                yield break;
            }

            var description = offerOperation.Desc;
            var offeredVideoSections = (description.sdp ?? string.Empty)
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Count(line => line.StartsWith("m=video", StringComparison.Ordinal));
            Diagnostic?.Invoke("Oferta WebRTC para " + viewerId + ": " + offeredVideoSections +
                " sección(es) m=video; cámara cercana " + (session.PreviewSender != null ? "reservada" : "no reservada") + ".");
            RTCSetSessionDescriptionAsyncOperation localOperation;
            try
            {
                localOperation = peer.SetLocalDescription(ref description);
            }
            catch (Exception ex)
            {
                Debug.LogError("[UnityStream] Could not set local description for " + viewerId + ": " + ex.Message);
                RemovePeer(viewerId);
                yield break;
            }

            yield return localOperation;

            if (!IsCurrentPeer(viewerId, session))
                yield break;

            if (localOperation.IsError)
            {
                Debug.LogError("[UnityStream] SetLocalDescription failed for " + viewerId + ": " + localOperation.Error.message);
                RemovePeer(viewerId);
                yield break;
            }

            SendSignal(new SignalMessage
            {
                type = "offer",
                targetId = viewerId,
                sdp = description.sdp
            });

            SendCameraCatalog(viewerId);
            Debug.Log("[UnityStream] WebRTC offer sent to viewer " + viewerId +
                ". Active viewers: " + _peers.Count);
        }

        // ── Calidad adaptativa de transmisión y recuperación de red ────────────
        private void ApplyStreamingProfile(RTCRtpSender sender, string viewerId, StreamingProfile? requestedProfile = null)
        {
            if (sender == null)
                return;

            var profile = requestedProfile ?? streamingProfile;
            ulong maxBitrate;
            uint maxFramerate = 30;
            if (_peers.TryGetValue(viewerId, out var configuredPeer) && configuredPeer.CurrentCamera != null)
            {
                var cameraConfig = cameraConfigurations.Find(x => x != null && x.camera == configuredPeer.CurrentCamera);
                if (cameraConfig != null) maxFramerate = (uint)Mathf.Clamp(cameraConfig.maxFramerate, 5, 60);
            }

            switch (profile)
            {
                case StreamingProfile.Balanced:
                    maxBitrate = 2500000;
                    break;

                case StreamingProfile.Quality:
                    maxBitrate = 4000000;
                    break;

                default:
                    // Rendimiento: captura a 720p, objetivo de 30 FPS y un límite de bitrate conservador
                    // por espectador para reducir la carga de CPU y de red.
                    maxBitrate = 1500000;
                    break;
            }

            try
            {
                var parameters = sender.GetParameters();
                if (parameters.encodings == null || parameters.encodings.Length == 0)
                {
                    Debug.LogWarning("[UnityStream] No RTP encoding parameters available for " + viewerId +
                        ". Using WebRTC defaults.");
                    return;
                }

                // Unity.WebRTC 3.0 expone estos campos en RTCRtpEncodingParameters.
                // El bitrate se expresa en bits por segundo.
                var effectiveScale = Mathf.Clamp01(_adaptiveBitrateScale * GetNetworkScale(viewerId));
                maxBitrate = (ulong)(maxBitrate * effectiveScale);
                maxFramerate = (uint)Mathf.Max(5f, Mathf.RoundToInt(maxFramerate * effectiveScale));
                parameters.encodings[0].maxBitrate = maxBitrate;
                parameters.encodings[0].maxFramerate = maxFramerate;

                var result = sender.SetParameters(parameters);
                if (result.errorType != RTCErrorType.None)
                {
                    Debug.LogWarning("[UnityStream] Could not apply streaming profile for " +
                        viewerId + ": " + result.message);
                    return;
                }

                Debug.Log("[UnityStream] Profile " + profile + " applied to " + viewerId +
                    " | max bitrate: " + (maxBitrate / 1000000f).ToString("0.0") +
                    " Mbps | max FPS: " + maxFramerate);
            }
            catch (Exception ex)
            {
                // Mantener activa la conexión si la plataforma o el códec no permiten modificar
                // los parámetros del emisor; WebRTC continuará usando los valores negociados.
                Debug.LogWarning("[UnityStream] Sender profile unavailable for " +
                    viewerId + ". Using WebRTC defaults. " + ex.Message);
            }
        }

        private float GetNetworkScale(string viewerId) =>
            _peers.TryGetValue(viewerId, out var session) ? session.NetworkScale : 1f;

        private IEnumerator RecoverPeer(string viewerId, PeerSession session)
        {
            yield return new WaitForSecondsRealtime(2f);
            if (!IsCurrentPeer(viewerId, session) || !session.IceFailed)
            {
                if (session != null) session.RecoveryQueued = false;
                yield break;
            }

            if (session.RecoveryAttempts >= 4)
            {
                SendSignal(new SignalMessage { type = "viewer_error", targetId = viewerId, message = "No se pudo recuperar la conexión WebRTC después de cuatro intentos. Comprueba la red y vuelve a conectar el visor." });
                RemovePeer(viewerId);
                yield break;
            }

            var nextAttempt = session.RecoveryAttempts + 1;
            var retryDelay = Mathf.Min(2f * Mathf.Pow(2f, session.RecoveryAttempts), 15f);
            Diagnostic?.Invoke("Reintentando WebRTC para " + viewerId + " (" + nextAttempt + "/4) en " + retryDelay.ToString("0") + " s.");
            yield return new WaitForSecondsRealtime(retryDelay);
            if (!IsCurrentPeer(viewerId, session) || !session.IceFailed)
                yield break;
            RemovePeer(viewerId);
            StartCoroutine(CreateOffer(viewerId, nextAttempt, session.CanEdit));
        }

        private bool IsCurrentPeer(string viewerId, PeerSession session) =>
            _peers.TryGetValue(viewerId, out var current) && ReferenceEquals(current, session);

        private void HandleRemoteCommand(SignalMessage message)
        {
            if (string.IsNullOrWhiteSpace(message.from) || string.IsNullOrWhiteSpace(message.commandId))
                return;

            var hasViewer = _peers.TryGetValue(message.from, out var viewer);
            var status = "executed";
            var result = "Comando ejecutado.";
            var error = string.Empty;

            switch ((message.commandName ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "get_status":
                    result = "{\"deviceId\":\"" + _deviceId +
                        "\",\"connectionState\":\"" + ConnectionState +
                        "\",\"connectedViewers\":" + _peers.Count +
                        ",\"activeCameras\":" + _cameraCaptures.Count + "}";
                    break;

                case "pause_stream":
                    if (!hasViewer) { status = "error"; error = "El espectador ya no está conectado."; }
                    else if (!PauseViewerStream(viewer)) { status = "error"; error = "No se pudo pausar la transmisión."; }
                    break;

                case "resume_stream":
                    if (!hasViewer) { status = "error"; error = "El espectador ya no está conectado."; }
                    else if (!ResumeViewerStream(viewer)) { status = "error"; error = "No se pudo reanudar la transmisión."; }
                    break;

                case "select_camera":
                    if (!hasViewer || string.IsNullOrWhiteSpace(message.cameraId))
                    { status = "error"; error = "Es necesario indicar una cámara y mantener el visor conectado."; }
                    else if (!SelectCameraForViewer(viewer, message.cameraId)) { status = "error"; error = "No se pudo seleccionar la cámara solicitada."; }
                    break;

                case "set_quality":
                    if (!hasViewer || !Enum.TryParse(message.quality, true, out StreamingProfile requestedQuality))
                    { status = "error"; error = "Perfil de calidad no válido o visor desconectado."; }
                    else
                    {
                        viewer.Quality = requestedQuality;
                        ApplyStreamingProfile(viewer.Sender, viewer.ViewerId, requestedQuality);
                    }
                    break;

                case "reconnect":
                    SendCommandResult(message, "executed", "Se ha solicitado la reconexión del emisor.", string.Empty);
                    StartCoroutine(ReconnectAfterCommand());
                    return;

                default:
                    if (!UnityStreamCommandRegistry.TryExecute(message.commandName, message.commandArguments, out result, out error))
                        status = "error";
                    break;
            }

            SendCommandResult(message, status, result, error);
        }

        private void SendCommandCatalog(string controllerId)
        {
            SendSignal(new SignalMessage
            {
                type = "command_catalog",
                targetId = controllerId,
                commandCatalog = UnityStreamCommandRegistry.BuildCatalogJson()
            });
        }

        private void SendCommandResult(SignalMessage request, string status, string result, string error)
        {
            SendSignal(new SignalMessage
            {
                type = "command_result",
                targetId = request.from,
                commandId = request.commandId,
                commandName = request.commandName,
                status = status,
                result = result,
                error = error
            });
        }

        private IEnumerator ReconnectAfterCommand()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Reconnect();
        }

        // ── Procesamiento SDP/ICE y cierre de conexiones entre pares ────────────
        private IEnumerator ApplyAnswer(PeerSession session, string sdp)
        {
            if (session == null || session.Peer == null || string.IsNullOrWhiteSpace(sdp))
                yield break;

            var answer = new RTCSessionDescription
            {
                type = RTCSdpType.Answer,
                sdp = sdp
            };

            var operation = session.Peer.SetRemoteDescription(ref answer);
            yield return operation;

            if (!IsCurrentPeer(session.ViewerId, session))
                yield break;

            if (operation.IsError)
            {
                Debug.LogError("[UnityStream] SetRemoteDescription failed for " +
                    session.ViewerId + ": " + operation.Error.message);
                session.IceFailed = true;
                if (!session.RecoveryQueued)
                {
                    session.RecoveryQueued = true;
                    _failedPeers.Enqueue(session.ViewerId);
                }
                yield break;
            }

            session.RemoteDescriptionSet = true;
            while (session.PendingIce.Count > 0)
                AddRemoteIce(session, session.PendingIce.Dequeue());

            Debug.Log("[UnityStream] Viewer connected: " + session.ViewerId);
            ViewerConnected?.Invoke(session.ViewerId);
            Diagnostic?.Invoke("Espectador conectado: " + session.ViewerId);
        }

        private void AddRemoteIce(PeerSession session, SignalMessage message)
        {
            if (session?.Peer == null || string.IsNullOrWhiteSpace(message.candidate))
                return;

            try
            {
                using var candidate = new RTCIceCandidate(new RTCIceCandidateInit
                {
                    candidate = message.candidate,
                    sdpMid = string.IsNullOrEmpty(message.sdpMid) ? "0" : message.sdpMid,
                    sdpMLineIndex = message.sdpMLineIndex
                });
                session.Peer.AddIceCandidate(candidate);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not add ICE candidate for " +
                    session.ViewerId + ": " + ex.Message);
            }
        }

        private void RemovePeer(string viewerId)
        {
            if (!_peers.TryGetValue(viewerId, out var session))
                return;

            _peers.Remove(viewerId);
            if (_peers.Count == 0)
            {
                _adaptiveBitrateScale = 1f;
                _adaptationElapsed = 0f;
                _frameTimeAccumulator = 0f;
                _frameTimeSamples = 0;
            }
            try
            {
                session.MiniMapChannel?.Close();
                session.MiniMapChannel?.Dispose();
                session.ControlChannel?.Close();
                session.ControlChannel?.Dispose();
                session.Peer?.Close();
                session.Peer?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Error closing viewer " + viewerId + ": " + ex.Message);
            }

            Debug.Log("[UnityStream] Viewer removed: " + viewerId +
                ". Active viewers: " + _peers.Count);
            ViewerDisconnected?.Invoke(viewerId);
            Diagnostic?.Invoke("Espectador desconectado: " + viewerId);

            ReleaseCamera(session.CurrentCamera);
            ReleaseCamera(session.TopViewCamera);
            ReleaseCamera(session.PreviewCamera);
        }

        private void ReleaseAllCaptures()
        {
            foreach (var capture in _cameraCaptures.Values)
            {
                capture.Track?.Dispose();
                if (capture.Camera != null)
                {
                    capture.Camera.targetTexture = capture.PreviousTarget;
                    capture.Camera.enabled = false;
                }
            }
            _cameraCaptures.Clear();
        }

        // ── Transporte de señalización mediante WebSocket ──────────────────────
        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            var buffer = new byte[8192];

            try
            {
                while (socket != null && socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
                {
                    using var stream = new MemoryStream();
                    WebSocketReceiveResult result;

                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                        if (result.MessageType == WebSocketMessageType.Close)
                            return;

                        if (result.MessageType != WebSocketMessageType.Text || stream.Length + result.Count > 65536)
                            throw new InvalidDataException("Invalid or oversized signaling message.");

                        stream.Write(buffer, 0, result.Count);
                    }
                    while (!result.EndOfMessage);

                    var message = JsonUtility.FromJson<SignalMessage>(Encoding.UTF8.GetString(stream.ToArray()));
                    if (message != null)
                        _incoming.Enqueue(message);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    Debug.LogWarning("[UnityStream] Signaling receive loop ended: " + ex.Message);
                    try { socket?.Abort(); } catch { }
                }
            }
        }

        private async void SendSignal(SignalMessage message)
        {
            if (_socket == null || _socket.State != WebSocketState.Open || _cancellation == null)
                return;

            var socket = _socket;
            var cancellationToken = _cancellation.Token;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
                await _sendLock.WaitAsync(cancellationToken);
                try
                {
                    if (socket.State == WebSocketState.Open)
                        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
                }
                finally
                {
                    _sendLock.Release();
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is WebSocketException || ex is ObjectDisposedException)
            {
                Debug.LogWarning("[UnityStream] Signaling send failed: " + ex.Message);
            }
        }

        private void LogDiagnosticToUnityConsole(string message)
        {
            Debug.Log("[UnityStream][DIAGNÓSTICO] " + message);
        }

        // ── Cierre de Unity y liberación de recursos ────────────────────────────
        private void OnDestroy()
        {
            Diagnostic -= LogDiagnosticToUnityConsole;
            foreach (var viewerId in new List<string>(_peers.Keys))
                RemovePeer(viewerId);

            ReleaseAllCaptures();

            if (_cancellation != null)
            {
                _cancellation.Cancel();
                _cancellation.Dispose();
                _cancellation = null;
            }

            if (_socket != null)
            {
                try { _socket.Abort(); } catch { }
                _socket.Dispose();
                _socket = null;
            }
            SetConnectionState(UnityStreamConnectionState.Stopped);

            // Do not dispose the semaphore here: an in-flight async send may still
            // execute its finally block and release it after this component is destroyed.
        }

        // ── Modelos de señalización y estado por espectador ────────────────────
        private sealed class RemoteControlPacket
        {
            public string ViewerId { get; }
            public string Json { get; }
            public bool ChannelOpened { get; }

            public RemoteControlPacket(string viewerId, string json, bool channelOpened)
            {
                ViewerId = viewerId;
                Json = json;
                ChannelOpened = channelOpened;
            }
        }

        private sealed class MiniMapPacket
        {
            public string ViewerId { get; }
            public bool ChannelOpened { get; }
            public MiniMapPacket(string viewerId, bool channelOpened) { ViewerId = viewerId; ChannelOpened = channelOpened; }
        }

        private sealed class PeerSession
        {
            public string ViewerId { get; }
            public RTCPeerConnection Peer { get; }
            public RTCDataChannel ControlChannel { get; set; }
            public RTCDataChannel MiniMapChannel { get; set; }
            public bool CanEdit { get; set; }
            public Queue<SignalMessage> PendingIce { get; } = new();
            public bool RemoteDescriptionSet { get; set; }
            public bool IsPaused { get; set; }
            public bool MainVideoPaused { get; set; }
            public bool WaitingForCamera { get; set; }
            public RTCRtpSender Sender { get; set; }
            public RTCRtpSender TopViewSender { get; set; }
            public int TopViewMid { get; set; } = -1;
            public bool TopViewPaused { get; set; }
            public RTCRtpSender PreviewSender { get; set; }
            public int PreviewMid { get; set; } = -1;
            public bool PreviewPaused { get; set; }
            public Camera CurrentCamera { get; set; }
            public Camera TopViewCamera { get; set; }
            public Camera PreviewCamera { get; set; }
            public StreamingProfile Quality { get; set; } = StreamingProfile.Performance;
            public float NetworkScale { get; set; } = 1f;
            public float LastNetworkReportAt { get; set; }
            public int PoorNetworkSamples { get; set; }
            public int GoodNetworkSamples { get; set; }
            public int RecoveryAttempts { get; set; }
            public bool IceFailed { get; set; }
            public bool RecoveryQueued { get; set; }

            public PeerSession(string viewerId, RTCPeerConnection peer)
            {
                ViewerId = viewerId;
                Peer = peer;
            }
        }

        [Serializable]
        private sealed class RegisterRequest
        {
            public string deviceId;
            public string deviceName;
            public string applicationVersion;
        }

        [Serializable]
        private sealed class SignalMessage
        {
            public string type;
            public string connectionId;
            public string deviceId;
            public string role;
            public string viewerId;
            public string publisherId;
            public string targetId;
            public string from;
            public string sdp;
            public string candidate;
            public string sdpMid;
            public int sdpMLineIndex;
            public string message;
            public string cameraId;
            public string quality;
            public string commandId;
            public string commandName;
            public string commandArguments;
            public string commandCatalog;
            public string controllerId;
            public string status;
            public string result;
            public string error;
            public bool canEdit;
            public float rttMs;
            public float lossPercent;
            public CameraInfo[] cameras;
            public int topViewMid = -1;
            public int previewMid = -1;
        }

        [Serializable]
        private sealed class CameraConfiguration
        {
            public Camera camera;
            public string displayName = "";
            public bool enabled = true;
            [Range(320, 1920)] public int width = 1280;
            [Range(240, 1080)] public int height = 720;
            [Range(5, 60)] public int maxFramerate = 30;
        }

        [Serializable]
        private sealed class CameraInfo { public string id; public string name; }
        private sealed class CameraCapture
        {
            public Camera Camera { get; }
            public RenderTexture PreviousTarget { get; }
            public VideoStreamTrack Track { get; }
            public int Users { get; set; }
            public CameraCapture(Camera camera, RenderTexture previousTarget, VideoStreamTrack track)
            { Camera = camera; PreviousTarget = previousTarget; Track = track; }
        }

        private const string DeviceIdPreferenceKey = "UnityStream.DeviceId";
        private static string _runtimeDeviceId;

        public static string GetOrCreateDeviceId()
        {
            if (!string.IsNullOrWhiteSpace(_runtimeDeviceId)) return _runtimeDeviceId;
            var projectPath = string.IsNullOrWhiteSpace(Application.dataPath)
                ? Application.productName : Path.GetFullPath(Application.dataPath);
            byte[] scopeBytes;
            using (var sha256 = SHA256.Create())
                scopeBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(projectPath));
            var projectScope = Convert.ToBase64String(scopeBytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
            var preferenceKey = DeviceIdPreferenceKey + "." + projectScope;
            var id = PlayerPrefs.GetString(preferenceKey, string.Empty);
            if (string.IsNullOrWhiteSpace(id) || !Guid.TryParse(id, out _))
            {
                id = Guid.NewGuid().ToString();
                PlayerPrefs.SetString(preferenceKey, id);
                PlayerPrefs.Save();
            }
            _runtimeDeviceId = id;
            return _runtimeDeviceId;
        }

        public static string GetDefaultDeviceName()
        {
            var projectFolder = Path.GetFileName(Path.GetDirectoryName(Application.dataPath.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? string.Empty);
            if (string.IsNullOrWhiteSpace(projectFolder)) projectFolder = Application.productName;
            return string.IsNullOrWhiteSpace(projectFolder) ? SystemInfo.deviceName :
                $"{SystemInfo.deviceName} - {projectFolder}";
        }
    }
}
