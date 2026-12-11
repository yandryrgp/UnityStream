using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using UnityStream.Server.Models;

namespace UnityStream.Server.Services;

/// <summary>
/// Servicio de señalización para la red local. Reenvía únicamente mensajes SDP e ICE;
/// el vídeo y el audio no pasan por este servidor. Se admite un emisor por dispositivo registrado.
/// </summary>
public sealed class SignalingBroker
{
    private const int MaxMessageBytes = 64 * 1024;
    private readonly ConcurrentDictionary<Guid, ClientSession> _publishers = new();
    private readonly ConcurrentDictionary<string, ClientSession> _viewers = new();
    private readonly ConcurrentDictionary<string, ClientSession> _controllers = new();
    private readonly object _editorLock = new();
    private readonly Dictionary<Guid, string> _editorOwners = new();
    private readonly ConcurrentQueue<MetricSample> _metricHistory = new();
    private readonly ConcurrentQueue<TraceEvent> _eventHistory = new();
    private const int MaxMetricSamples = 5000;
    private const int MaxTraceEvents = 1000;

    // ── Registro de sesiones y ciclo de vida de las conexiones ────────────────
    private void AddTraceEvent(Guid deviceId, string connectionId, string role, string type, string details)
    {
        _eventHistory.Enqueue(new TraceEvent(DateTimeOffset.UtcNow, deviceId, connectionId, role, type, details));
        while (_eventHistory.Count > MaxTraceEvents && _eventHistory.TryDequeue(out _)) { }
    }

    public async Task HandleClientAsync(
        Guid deviceId,
        string role,
        WebSocket socket,
        CancellationToken cancellationToken,
        bool isAdministrator = false)
    {
        var session = new ClientSession(Guid.NewGuid().ToString("N"), deviceId, role, socket, isAdministrator);
        bool added;
        if (role == "publisher")
        {
            added = _publishers.TryAdd(deviceId, session);
        }
        else if (role == "controller")
        {
            added = _controllers.TryAdd(session.Id, session);
        }
        else
        {
            lock (_editorLock)
            {
                added = _viewers.TryAdd(session.Id, session);
                if (added && isAdministrator)
                {
                    session.CanEdit = true;
                    if (!_editorOwners.ContainsKey(deviceId)) _editorOwners[deviceId] = session.Id;
                }
            }
        }

        if (!added)
        {
            await SendAsync(session, new { type = "error", message = "A publisher is already connected for this device." }, cancellationToken);
            await CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Publisher already connected", cancellationToken);
            return;
        }

        AddTraceEvent(deviceId, session.Id, role, "connected", role + " conectado.");

        try
        {
            await SendAsync(session, new
            {
                type = "hello",
                connectionId = session.Id,
                deviceId,
                role,
                canEdit = session.CanEdit
            }, cancellationToken);

            if (role == "publisher")
            {
                foreach (var viewer in GetViewers(deviceId))
                {
                    await SendAsync(viewer, new { type = "publisher_connected", publisherId = session.Id }, cancellationToken);
                    await SendAsync(session, new { type = "viewer_connected", viewerId = viewer.Id, canEdit = viewer.CanEdit }, cancellationToken);
                }
                foreach (var controller in GetControllers(deviceId))
                {
                    await SendAsync(controller, new { type = "publisher_connected", publisherId = session.Id }, cancellationToken);
                    await SendAsync(session, new { type = "controller_connected", controllerId = controller.Id }, cancellationToken);
                }
            }
            else if (role == "controller" && _publishers.TryGetValue(deviceId, out var controllerPublisher))
            {
                await SendAsync(session, new { type = "publisher_connected", publisherId = controllerPublisher.Id }, cancellationToken);
                await SendAsync(controllerPublisher, new { type = "controller_connected", controllerId = session.Id }, cancellationToken);
            }
            else if (_publishers.TryGetValue(deviceId, out var publisher))
            {
                await SendAsync(session, new { type = "publisher_connected", publisherId = publisher.Id }, cancellationToken);
                await SendAsync(publisher, new { type = "viewer_connected", viewerId = session.Id, canEdit = session.CanEdit }, cancellationToken);
            }
            else
            {
                await SendAsync(session, new { type = "waiting_for_publisher" }, cancellationToken);
            }

            await ReceiveLoopAsync(session, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (WebSocketException)
        {
        }
        catch (JsonException)
        {
            await TrySendAsync(session, new { type = "error", message = "Malformed JSON signaling message." });
        }
        catch (InvalidOperationException)
        {
            await TrySendAsync(session, new { type = "error", message = "Invalid signaling message format." });
        }
        finally
        {
            await DisconnectAsync(session);
        }
    }

    // ── Recepción de WebSocket y enrutamiento de mensajes ────────────────────
    private async Task ReceiveLoopAsync(ClientSession sender, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];

        while (sender.Socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;

            do
            {
                result = await sender.Socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                    return;

                if (result.MessageType != WebSocketMessageType.Text)
                    throw new WebSocketException("Only text signaling messages are supported.");

                if (message.Length + result.Count > MaxMessageBytes)
                    throw new WebSocketException("Signaling message is too large.");

                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            using var document = JsonDocument.Parse(message.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                continue;

            var type = ReadString(root, "type");
            var targetId = ReadString(root, "targetId");

            if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(targetId))
                continue;

            ClientSession? target = null;
            if (sender.Role == "publisher" &&
                (type is "offer" or "camera_catalog" or "camera_selected" or "camera_error" or "camera_unavailable" or "camera_available" or "viewer_rejected" or "viewer_error" or "quality_updated" or "command_result" or "command_catalog"))
            {
                if (_viewers.TryGetValue(targetId, out var viewer) && viewer.DeviceId == sender.DeviceId)
                    target = viewer;
                else if (_controllers.TryGetValue(targetId, out var controller) && controller.DeviceId == sender.DeviceId)
                    target = controller;
            }
            else if ((sender.Role == "viewer" && sender.IsAdministrator || sender.Role == "controller") &&
                     (type is "command" or "refresh_command_catalog") &&
                     _publishers.TryGetValue(sender.DeviceId, out var commandPublisher))
            {
                // Los comandos se enrutan al emisor registrado para el mismo dispositivo.
                // No dependemos del publisherId almacenado en el navegador: puede quedar obsoleto
                // tras una reconexión y provocar "Invalid signaling target".
                target = commandPublisher;
                if (!string.Equals(commandPublisher.Id, targetId, StringComparison.Ordinal))
                    Console.WriteLine("[UnityStream][COMMANDS][ROUTE] targetId obsoleto. role=" + sender.Role +
                        " type=" + type + " requestedTarget=" + targetId +
                        " activePublisher=" + commandPublisher.Id + " deviceId=" + sender.DeviceId);
            }
            else if (sender.Role == "viewer" && !sender.IsAdministrator &&
                     (type is "answer" or "network_quality" or "main_video_pause" or "main_video_resume") &&
                     _publishers.TryGetValue(sender.DeviceId, out var viewerPublisher) && viewerPublisher.Id == targetId)
                target = viewerPublisher;
            else if ((sender.Role == "viewer" && sender.IsAdministrator || sender.Role == "controller") &&
                     (type is "answer" or "select_camera" or "set_quality" or "network_quality" or "pause_stream" or "resume_stream" or "main_video_pause" or "main_video_resume" or "top_view_pause" or "top_view_resume" or "preview_pause" or "preview_resume") &&
                     _publishers.TryGetValue(sender.DeviceId, out var publisher) && publisher.Id == targetId)
                target = publisher;
            else if (type == "ice")
            {
                if (sender.Role == "publisher" &&
                    _viewers.TryGetValue(targetId, out var iceViewer) && iceViewer.DeviceId == sender.DeviceId)
                    target = iceViewer;
                else if (sender.Role == "viewer" &&
                         _publishers.TryGetValue(sender.DeviceId, out var icePublisher) && icePublisher.Id == targetId)
                    target = icePublisher;
            }

            if (target is null)
            {
                var registeredPublisher = _publishers.TryGetValue(sender.DeviceId, out var currentPublisher)
                    ? currentPublisher.Id
                    : "(ninguno)";
                Console.WriteLine(
                    "[UnityStream][SIGNALING][REJECTED] " +
                    "role=" + sender.Role +
                    " type=" + type +
                    " senderId=" + sender.Id +
                    " deviceId=" + sender.DeviceId +
                    " targetId=" + targetId +
                    " registeredPublisherId=" + registeredPublisher +
                    " socketState=" + sender.Socket.State);

                await SendAsync(sender, new
                {
                    type = "error",
                    message = "Invalid signaling target or message direction.",
                    rejectedType = type,
                    rejectedTargetId = targetId,
                    registeredPublisherId = registeredPublisher
                }, cancellationToken);
                continue;
            }

            var forwarded = new Dictionary<string, object?>
            {
                ["type"] = type,
                ["from"] = sender.Id
            };

            foreach (var field in new[] { "sdp", "candidate", "sdpMid", "sdpMLineIndex", "cameraId", "cameras", "topViewMid", "previewMid", "quality", "message", "commandId", "commandName", "commandArguments", "commandCatalog", "status", "result", "error", "rttMs", "lossPercent", "bitrateKbps", "fps", "frameWidth", "frameHeight", "jitterMs", "packetsLost", "packetsReceived", "framesDropped", "connectionState", "iceConnectionState" })
            {
                if (root.TryGetProperty(field, out var value))
                    forwarded[field] = JsonElementToObject(value);
            }

            CaptureProfileTelemetry(sender, target, root, type);
            await SendAsync(target, forwarded, cancellationToken);
        }
    }

    // ── Métricas e historial de diagnósticos ─────────────────────────────────
    private void CaptureProfileTelemetry(ClientSession sender, ClientSession target, JsonElement root, string type)
    {
        if (sender.Role == "publisher" && target.Role == "viewer")
        {
            if (type == "camera_catalog")
            {
                var cameras = new List<CameraSnapshot>();
                if (root.TryGetProperty("cameras", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        var id = ReadString(item, "id");
                        var name = ReadString(item, "name");
                        if (!string.IsNullOrWhiteSpace(id))
                            cameras.Add(new CameraSnapshot(id, string.IsNullOrWhiteSpace(name) ? id : name));
                    }
                }

                lock (sender.ProfileLock) sender.Cameras = cameras;
                lock (target.ProfileLock)
                {
                    target.Cameras = cameras;
                    target.CurrentCameraId = ReadString(root, "cameraId") ?? target.CurrentCameraId;
                    target.Quality = ReadString(root, "quality") ?? target.Quality;
                }
            }
            else if (type == "camera_selected")
            {
                var cameraId = ReadString(root, "cameraId");
                lock (target.ProfileLock) target.CurrentCameraId = cameraId ?? target.CurrentCameraId;
                AddTraceEvent(sender.DeviceId, target.Id, "viewer", "camera_selected", "Cámara seleccionada: " + (cameraId ?? "desconocida"));
            }
            else if (type == "quality_updated")
            {
                var quality = ReadString(root, "quality");
                lock (target.ProfileLock) target.Quality = quality ?? target.Quality;
                AddTraceEvent(sender.DeviceId, target.Id, "viewer", "quality_updated", "Perfil de calidad: " + (quality ?? "desconocido"));
            }
            else if (type == "camera_unavailable")
            {
                lock (target.ProfileLock) target.MediaState = "CameraUnavailable";
                AddTraceEvent(sender.DeviceId, target.Id, "viewer", "camera_unavailable", "La cámara dejó de estar disponible.");
            }
            else if (type == "camera_available")
            {
                lock (target.ProfileLock) target.MediaState = "Available";
                AddTraceEvent(sender.DeviceId, target.Id, "viewer", "camera_available", "La cámara volvió a estar disponible.");
            }
        }
        else if (sender.Role == "viewer" && type == "network_quality")
        {
            lock (sender.ProfileLock)
            {
                sender.LastMetricsAtUtc = DateTimeOffset.UtcNow;
                sender.RttMs = ReadNumber(root, "rttMs");
                sender.LossPercent = ReadNumber(root, "lossPercent");
                sender.BitrateKbps = ReadNumber(root, "bitrateKbps");
                sender.Fps = ReadNumber(root, "fps");
                sender.JitterMs = ReadNumber(root, "jitterMs");
                sender.FrameWidth = ReadInteger(root, "frameWidth");
                sender.FrameHeight = ReadInteger(root, "frameHeight");
                sender.PacketsLost = ReadInteger(root, "packetsLost");
                sender.PacketsReceived = ReadInteger(root, "packetsReceived");
                sender.FramesDropped = ReadInteger(root, "framesDropped");
                sender.WebRtcState = ReadString(root, "connectionState") ?? sender.WebRtcState;
                sender.IceState = ReadString(root, "iceConnectionState") ?? sender.IceState;
                sender.CurrentCameraId = ReadString(root, "cameraId") ?? sender.CurrentCameraId;
                sender.Quality = ReadString(root, "quality") ?? sender.Quality;
                sender.MediaState = "Streaming";
                _metricHistory.Enqueue(new MetricSample(
                    DateTimeOffset.UtcNow, sender.DeviceId, sender.Id, sender.CurrentCameraId, sender.Quality,
                    sender.RttMs, sender.LossPercent, sender.BitrateKbps, sender.Fps, sender.JitterMs,
                    sender.FrameWidth, sender.FrameHeight, sender.FramesDropped));
                while (_metricHistory.Count > MaxMetricSamples && _metricHistory.TryDequeue(out _)) { }
            }
        }
    }

    private static double? ReadNumber(JsonElement root, string property)
    {
        if (root.TryGetProperty(property, out var value) &&
            value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out var number) &&
            double.IsFinite(number))
            return number;
        return null;
    }

    private static int? ReadInteger(JsonElement root, string property)
    {
        if (root.TryGetProperty(property, out var value) &&
            value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out var number))
            return number;
        return null;
    }

    private sealed record CameraSnapshot(string Id, string Name);
    private sealed record MetricSample(
        DateTimeOffset timestampUtc, Guid deviceId, string viewerId, string? cameraId, string? quality,
        double? rttMs, double? lossPercent, double? bitrateKbps, double? fps, double? jitterMs,
        int? frameWidth, int? frameHeight, int? framesDropped);
    private sealed record TraceEvent(
        DateTimeOffset timestampUtc, Guid deviceId, string connectionId, string role, string type, string details);

    public (object publishers, object viewers, object metricsHistory, object events) GetProfileSnapshot()
    {
        var publishers = _publishers.Values.Select(session =>
        {
            lock (session.ProfileLock)
                return new
                {
                    deviceId = session.DeviceId,
                    connectionId = session.Id,
                    connectedAtUtc = session.ConnectedAt,
                    cameras = session.Cameras.ToArray()
                };
        }).ToArray();

        var viewers = _viewers.Values.Select(session =>
        {
            lock (session.ProfileLock)
                return new
                {
                    viewerId = session.Id,
                    deviceId = session.DeviceId,
                    canEdit = session.CanEdit,
                    connectedAtUtc = session.ConnectedAt,
                    lastMetricsAtUtc = session.LastMetricsAtUtc,
                    cameraId = session.CurrentCameraId,
                    quality = session.Quality,
                    mediaState = session.MediaState,
                    webRtcState = session.WebRtcState,
                    iceState = session.IceState,
                    rttMs = session.RttMs,
                    lossPercent = session.LossPercent,
                    bitrateKbps = session.BitrateKbps,
                    fps = session.Fps,
                    jitterMs = session.JitterMs,
                    frameWidth = session.FrameWidth,
                    frameHeight = session.FrameHeight,
                    packetsLost = session.PacketsLost,
                    packetsReceived = session.PacketsReceived,
                    framesDropped = session.FramesDropped,
                    cameras = session.Cameras.ToArray()
                };
        }).ToArray();

        return (publishers, viewers, _metricHistory.ToArray(), _eventHistory.ToArray());
    }

    // ── Limpieza de sesiones y transferencia del control del editor ──────────
    private async Task DisconnectAsync(ClientSession session)
    {
        AddTraceEvent(session.DeviceId, session.Id, session.Role, "disconnected", session.Role + " desconectado.");
        if (session.Role == "publisher")
        {
            if (_publishers.TryGetValue(session.DeviceId, out var currentPublisher) && ReferenceEquals(currentPublisher, session))
                _publishers.TryRemove(session.DeviceId, out _);
            foreach (var viewer in GetViewers(session.DeviceId))
                await TrySendAsync(viewer, new { type = "publisher_disconnected" });
            foreach (var controller in GetControllers(session.DeviceId))
                await TrySendAsync(controller, new { type = "publisher_disconnected" });
        }
        else if (session.Role == "controller")
        {
            if (_controllers.TryGetValue(session.Id, out var currentController) && ReferenceEquals(currentController, session))
                _controllers.TryRemove(session.Id, out _);
        }
        else
        {
            if (_viewers.TryGetValue(session.Id, out var currentViewer) && ReferenceEquals(currentViewer, session))
                _viewers.TryRemove(session.Id, out _);

            if (_publishers.TryGetValue(session.DeviceId, out var publisher))
                await TrySendAsync(publisher, new { type = "viewer_disconnected", viewerId = session.Id });

            if (session.CanEdit)
            {
                ClientSession? promoted = null;
                lock (_editorLock)
                {
                    if (_editorOwners.TryGetValue(session.DeviceId, out var ownerId) && ownerId == session.Id)
                    {
                        _editorOwners.Remove(session.DeviceId);
                        promoted = GetViewers(session.DeviceId).Where(viewer => viewer.IsAdministrator).OrderBy(viewer => viewer.ConnectedAt).FirstOrDefault();
                        if (promoted != null)
                        {
                            promoted.CanEdit = true;
                            _editorOwners[session.DeviceId] = promoted.Id;
                        }
                    }
                }

                if (promoted != null)
                {
                    await TrySendAsync(promoted, new { type = "viewer_access", canEdit = true, message = "Ahora tienes el control del editor de escena." });
                    if (_publishers.TryGetValue(session.DeviceId, out publisher))
                        await TrySendAsync(publisher, new { type = "viewer_promoted", viewerId = promoted.Id, canEdit = true });
                }
            }
        }

        if (session.Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            await CloseAsync(session.Socket, WebSocketCloseStatus.NormalClosure, "Disconnected", CancellationToken.None);

        // No liberar el semáforo aquí: los envíos concurrentes todavía podrían necesitar liberarlo al finalizar.
    }

    // ── Búsqueda de sesiones y serialización del protocolo ──────────────────
    private IEnumerable<ClientSession> GetViewers(Guid deviceId) =>
        _viewers.Values.Where(viewer => viewer.DeviceId == deviceId).ToArray();

    private IEnumerable<ClientSession> GetControllers(Guid deviceId) =>
        _controllers.Values.Where(controller => controller.DeviceId == deviceId).ToArray();

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static object? JsonElementToObject(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt32(out var number) => number,
        JsonValueKind.Number when value.TryGetDouble(out var decimalNumber) => decimalNumber,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.Array or JsonValueKind.Object => value.Clone(),
        _ => value.GetRawText()
    };

    // ── Envío seguro y cierre de conexiones WebSocket ────────────────────────
    private static async Task SendAsync(ClientSession session, object payload, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        await session.SendLock.WaitAsync(cancellationToken);
        try
        {
            if (session.Socket.State == WebSocketState.Open)
                await session.Socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
        }
        finally
        {
            session.SendLock.Release();
        }
    }

    private static async Task TrySendAsync(ClientSession session, object payload)
    {
        try { await SendAsync(session, payload, CancellationToken.None); }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or OperationCanceledException) { }
    }

    private static async Task CloseAsync(WebSocket socket, WebSocketCloseStatus status, string description, CancellationToken cancellationToken)
    {
        try
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await socket.CloseAsync(status, description, cancellationToken);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    // ── Estado interno de cada conexión ─────────────────────────────────────
    private sealed class ClientSession(string id, Guid deviceId, string role, WebSocket socket, bool isAdministrator)
    {
        public string Id { get; } = id;
        public Guid DeviceId { get; } = deviceId;
        public string Role { get; } = role;
        public WebSocket Socket { get; } = socket;
        public bool IsAdministrator { get; } = isAdministrator;
        public DateTimeOffset ConnectedAt { get; } = DateTimeOffset.UtcNow;
        public bool CanEdit { get; set; }
        public object ProfileLock { get; } = new();
        public List<CameraSnapshot> Cameras { get; set; } = [];
        public string? CurrentCameraId { get; set; }
        public string? Quality { get; set; }
        public string MediaState { get; set; } = "Waiting";
        public string WebRtcState { get; set; } = "new";
        public string IceState { get; set; } = "new";
        public DateTimeOffset? LastMetricsAtUtc { get; set; }
        public double? RttMs { get; set; }
        public double? LossPercent { get; set; }
        public double? BitrateKbps { get; set; }
        public double? Fps { get; set; }
        public double? JitterMs { get; set; }
        public int? FrameWidth { get; set; }
        public int? FrameHeight { get; set; }
        public int? PacketsLost { get; set; }
        public int? PacketsReceived { get; set; }
        public int? FramesDropped { get; set; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }
}
