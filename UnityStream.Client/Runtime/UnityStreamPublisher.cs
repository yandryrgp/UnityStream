using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    /// Publishes one Unity camera to multiple live UnityStream viewers.
    /// Each viewer gets an independent RTCPeerConnection while the camera track
    /// is captured once and shared by the peer connections.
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

        [Header("Streaming Performance")]
        [SerializeField] private StreamingProfile streamingProfile = StreamingProfile.Performance;

        private enum StreamingProfile
        {
            Performance,
            Balanced,
            Quality
        }

        private readonly ConcurrentQueue<SignalMessage> _incoming = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly Dictionary<string, PeerSession> _peers = new();

        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private VideoStreamTrack _videoTrack;
        private RenderTexture _previousTarget;
        private bool _hasPreviousTarget;
        private string _deviceId;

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
                    ? UnityStreamClient.GetDefaultDeviceName()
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

            Debug.Log("[UnityStream] Publisher connected. DeviceId: " + _deviceId + ". Waiting for viewers.");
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
                    if (!string.IsNullOrWhiteSpace(message.viewerId) && !_peers.ContainsKey(message.viewerId))
                        StartCoroutine(CreateOffer(message.viewerId));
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
                        RemovePeer(message.viewerId);
                    break;

                case "error":
                    Debug.LogWarning("[UnityStream] Signaling error: " + message.message);
                    break;
            }
        }

        private void EnsureVideoTrack()
        {
            if (_videoTrack != null)
                return;

            _previousTarget = captureCamera.targetTexture;
            _hasPreviousTarget = true;
            _videoTrack = captureCamera.CaptureStreamTrack(width, height);
            Debug.Log("[UnityStream] Camera capture track created.");
        }

        private IEnumerator CreateOffer(string viewerId)
        {
            if (_peers.ContainsKey(viewerId))
                yield break;

            EnsureVideoTrack();

            RTCConfiguration configuration = default;
            configuration.iceServers = Array.Empty<RTCIceServer>();
            var peer = new RTCPeerConnection(ref configuration);
            var session = new PeerSession(viewerId, peer);
            _peers.Add(viewerId, session);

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
                // The same captured video track is attached to each independent peer.
                var sender = peer.AddTrack(_videoTrack);
                ApplyStreamingProfile(sender, viewerId);

                // Synchronize WebRTC video frames with the Unity application loop
                // after ICE connects, avoiding unnecessary frame queueing/latency.
                peer.OnIceConnectionChange = state =>
                {
                    if (state != RTCIceConnectionState.Connected &&
                        state != RTCIceConnectionState.Completed)
                        return;

                    try
                    {
                        sender.SyncApplicationFramerate = true;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[UnityStream] Could not synchronize sender framerate for " +
                            viewerId + ": " + ex.Message);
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

            // Unity coroutines cannot yield inside a try block that has a catch clause.
            yield return offerOperation;

            if (offerOperation.IsError)
            {
                Debug.LogError("[UnityStream] CreateOffer failed for " + viewerId + ": " + offerOperation.Error.message);
                RemovePeer(viewerId);
                yield break;
            }

            var description = offerOperation.Desc;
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

            Debug.Log("[UnityStream] WebRTC offer sent to viewer " + viewerId +
                ". Active viewers: " + _peers.Count);
        }

        private void ApplyStreamingProfile(RTCRtpSender sender, string viewerId)
        {
            if (sender == null)
                return;

            ulong maxBitrate;
            uint maxFramerate = 30;

            switch (streamingProfile)
            {
                case StreamingProfile.Balanced:
                    maxBitrate = 2500000;
                    break;

                case StreamingProfile.Quality:
                    maxBitrate = 4000000;
                    break;

                default:
                    // Performance: 720p capture, 30 FPS target and a conservative
                    // per-viewer bitrate ceiling to limit CPU/network pressure.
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

                // Unity.WebRTC 3.0 exposes these fields on RTCRtpEncodingParameters.
                // Bitrate is expressed in bits per second.
                parameters.encodings[0].maxBitrate = maxBitrate;
                parameters.encodings[0].maxFramerate = maxFramerate;

                var result = sender.SetParameters(parameters);
                if (result.errorType != RTCErrorType.None)
                {
                    Debug.LogWarning("[UnityStream] Could not apply streaming profile for " +
                        viewerId + ": " + result.message);
                    return;
                }

                Debug.Log("[UnityStream] Profile " + streamingProfile + " applied to " + viewerId +
                    " | max bitrate: " + (maxBitrate / 1000000f).ToString("0.0") +
                    " Mbps | max FPS: " + maxFramerate);
            }
            catch (Exception ex)
            {
                // Keep the peer alive if a platform/codec does not support changing
                // sender parameters; WebRTC will continue with its negotiated defaults.
                Debug.LogWarning("[UnityStream] Sender profile unavailable for " +
                    viewerId + ". Using WebRTC defaults. " + ex.Message);
            }
        }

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

            if (operation.IsError)
            {
                Debug.LogError("[UnityStream] SetRemoteDescription failed for " +
                    session.ViewerId + ": " + operation.Error.message);
                yield break;
            }

            session.RemoteDescriptionSet = true;
            while (session.PendingIce.Count > 0)
                AddRemoteIce(session, session.PendingIce.Dequeue());

            Debug.Log("[UnityStream] Viewer connected: " + session.ViewerId);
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
            try
            {
                session.Peer?.Close();
                session.Peer?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UnityStream] Error closing viewer " + viewerId + ": " + ex.Message);
            }

            Debug.Log("[UnityStream] Viewer removed: " + viewerId +
                ". Active viewers: " + _peers.Count);

            if (_peers.Count == 0)
                ReleaseVideoTrack();
        }

        private void ReleaseVideoTrack()
        {
            _videoTrack?.Dispose();
            _videoTrack = null;

            if (_hasPreviousTarget && captureCamera != null)
                captureCamera.targetTexture = _previousTarget;

            _previousTarget = null;
            _hasPreviousTarget = false;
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

        private void OnDestroy()
        {
            foreach (var viewerId in new List<string>(_peers.Keys))
                RemovePeer(viewerId);

            ReleaseVideoTrack();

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

        private sealed class PeerSession
        {
            public string ViewerId { get; }
            public RTCPeerConnection Peer { get; }
            public Queue<SignalMessage> PendingIce { get; } = new();
            public bool RemoteDescriptionSet { get; set; }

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
        }
    }
}
