using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.WebRTC;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityStream.Client
{
    /// <summary>
    /// Publishes one Unity camera to one live UnityStream viewer.
    /// Signaling uses the UnityStream WebSocket endpoint; video travels peer-to-peer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnityStreamPublisher : MonoBehaviour
    {
        [Header("Server")]
        [SerializeField] private string serverBaseUrl = "http://localhost:5080";
        [SerializeField] private string deviceNameOverride = "";

        [Header("Capture")]
        [SerializeField] private Camera captureCamera;
        [SerializeField, Range(320, 1920)] private int width = 1280;
        [SerializeField, Range(240, 1080)] private int height = 720;

        private readonly ConcurrentQueue<SignalMessage> _incoming = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly System.Collections.Generic.Queue<SignalMessage> _pendingIce = new();

        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private RTCPeerConnection _peer;
        private VideoStreamTrack _videoTrack;
        private RenderTexture _previousTarget;
        private string _deviceId;
        private string _viewerId;
        private bool _remoteDescriptionSet;
        private bool _hasPreviousTarget;

        private void Start()
        {
            if (captureCamera == null)
                captureCamera = Camera.main;

            if (captureCamera == null)
            {
                Debug.LogError("[UnityStream] Assign a capture camera or tag one as MainCamera.");
                enabled = false;
                return;
            }

            _deviceId = UnityStreamClient.GetOrCreateDeviceId();
            _cancellation = new CancellationTokenSource();
            StartCoroutine(WebRTC.Update());
            StartCoroutine(RegisterAndConnect());
        }

        private IEnumerator RegisterAndConnect()
        {
            serverBaseUrl = serverBaseUrl.Trim().TrimEnd('/');
            if (!Uri.TryCreate(serverBaseUrl, UriKind.Absolute, out var serverUri) ||
                (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
            {
                Debug.LogError("[UnityStream] Server URL must use http or https.");
                yield break;
            }

            var register = new RegisterRequest
            {
                deviceId = _deviceId,
                deviceName = string.IsNullOrWhiteSpace(deviceNameOverride)
                    ? SystemInfo.deviceName
                    : deviceNameOverride.Trim(),
                applicationVersion = Application.version
            };

            var json = JsonUtility.ToJson(register);
            using (var request = new UnityWebRequest(serverBaseUrl + "/api/devices/register", "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 8;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError("[UnityStream] Device registration failed: " + request.error);
                    yield break;
                }
            }

            var builder = new UriBuilder(serverUri)
            {
                Scheme = serverUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
                Path = "/ws/signaling",
                Query = "role=publisher&deviceId=" + Uri.EscapeDataString(_deviceId)
            };

            _socket = new ClientWebSocket();
            var connectTask = _socket.ConnectAsync(builder.Uri, _cancellation.Token);
            while (!connectTask.IsCompleted)
                yield return null;

            if (connectTask.IsFaulted || connectTask.IsCanceled)
            {
                Debug.LogError("[UnityStream] Signaling connection failed: " +
                    (connectTask.Exception?.GetBaseException().Message ?? "Connection cancelled."));
                yield break;
            }

            Debug.Log("[UnityStream] Publisher connected to signaling server.");
            _ = ReceiveLoopAsync(_cancellation.Token);
        }

        private void Update()
        {
            while (_incoming.TryDequeue(out var message))
                HandleSignal(message);
        }

        private void HandleSignal(SignalMessage message)
        {
            switch (message.type)
            {
                case "hello":
                    Debug.Log("[UnityStream] Signaling session ready.");
                    break;

                case "viewer_connected":
                    if (_peer == null)
                    {
                        _viewerId = message.viewerId;
                        StartCoroutine(CreateOffer());
                    }
                    break;

                case "answer":
                    if (_peer != null && message.from == _viewerId)
                        StartCoroutine(ApplyAnswer(message.sdp));
                    break;

                case "ice":
                    if (_peer == null || message.from != _viewerId)
                        break;

                    if (!_remoteDescriptionSet)
                    {
                        _pendingIce.Enqueue(message);
                        break;
                    }

                    AddRemoteIce(message);
                    break;

                case "viewer_disconnected":
                    if (message.viewerId == _viewerId)
                    {
                        Debug.Log("[UnityStream] Viewer disconnected.");
                        ClosePeer();
                    }
                    break;

                case "error":
                    Debug.LogWarning("[UnityStream] Signaling error: " + message.message);
                    break;
            }
        }

        private IEnumerator CreateOffer()
        {
            ClosePeer();

            RTCConfiguration configuration = default;
            configuration.iceServers = Array.Empty<RTCIceServer>();
            _peer = new RTCPeerConnection(ref configuration);
            _peer.OnIceCandidate = candidate =>
            {
                if (candidate == null || string.IsNullOrEmpty(_viewerId))
                    return;

                SendSignal(new SignalMessage
                {
                    type = "ice",
                    targetId = _viewerId,
                    candidate = candidate.Candidate,
                    sdpMid = candidate.SdpMid,
                    sdpMLineIndex = candidate.SdpMLineIndex ?? 0
                });
            };

            _previousTarget = captureCamera.targetTexture;
            _hasPreviousTarget = true;
            _videoTrack = captureCamera.CaptureStreamTrack(width, height);
            _peer.AddTrack(_videoTrack);

            var offerOperation = _peer.CreateOffer();
            yield return offerOperation;

            if (offerOperation.IsError)
            {
                Debug.LogError("[UnityStream] CreateOffer failed: " + offerOperation.Error.message);
                ClosePeer();
                yield break;
            }

            var description = offerOperation.Desc;
            var localOperation = _peer.SetLocalDescription(ref description);
            yield return localOperation;

            if (localOperation.IsError)
            {
                Debug.LogError("[UnityStream] SetLocalDescription failed: " + localOperation.Error.message);
                ClosePeer();
                yield break;
            }

            SendSignal(new SignalMessage
            {
                type = "offer",
                targetId = _viewerId,
                sdp = description.sdp
            });

            Debug.Log("[UnityStream] WebRTC offer sent to viewer " + _viewerId);
        }

        private IEnumerator ApplyAnswer(string sdp)
        {
            var answer = new RTCSessionDescription
            {
                type = RTCSdpType.Answer,
                sdp = sdp
            };

            var operation = _peer.SetRemoteDescription(ref answer);
            yield return operation;

            if (operation.IsError)
            {
                Debug.LogError("[UnityStream] SetRemoteDescription failed: " + operation.Error.message);
                yield break;
            }

            _remoteDescriptionSet = true;
            while (_pendingIce.Count > 0)
                AddRemoteIce(_pendingIce.Dequeue());

            Debug.Log("[UnityStream] WebRTC answer applied.");
        }

        private void AddRemoteIce(SignalMessage message)
        {
            try
            {
                using var candidate = new RTCIceCandidate(new RTCIceCandidateInit
                {
                    candidate = message.candidate,
                    sdpMid = string.IsNullOrEmpty(message.sdpMid) ? "0" : message.sdpMid,
                    sdpMLineIndex = message.sdpMLineIndex
                });
                _peer.AddIceCandidate(candidate);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Could not add remote ICE candidate: " + ex.Message);
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
        {
            var buffer = new byte[8192];

            try
            {
                while (_socket != null && _socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
                {
                    using var stream = new MemoryStream();
                    WebSocketReceiveResult result;

                    do
                    {
                        result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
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
                    Debug.LogWarning("[UnityStream] Signaling receive loop ended: " + ex.Message);
            }
        }

        private async void SendSignal(SignalMessage message)
        {
            if (_socket == null || _socket.State != WebSocketState.Open || _cancellation == null)
                return;

            try
            {
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
                await _sendLock.WaitAsync(_cancellation.Token);
                try
                {
                    if (_socket.State == WebSocketState.Open)
                        await _socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, _cancellation.Token);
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

        private void ClosePeer()
        {
            _remoteDescriptionSet = false;
            _pendingIce.Clear();

            if (_peer != null)
            {
                _peer.Close();
                _peer.Dispose();
                _peer = null;
            }

            _videoTrack?.Dispose();
            _videoTrack = null;

            if (_hasPreviousTarget && captureCamera != null)
                captureCamera.targetTexture = _previousTarget;

            _previousTarget = null;
            _hasPreviousTarget = false;
        }

        private void OnDestroy()
        {
            ClosePeer();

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

            _sendLock.Dispose();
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
        }
    }
}
