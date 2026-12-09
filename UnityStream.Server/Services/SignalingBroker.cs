using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using UnityStream.Server.Models;

namespace UnityStream.Server.Services;

/// <summary>
/// Small LAN signaling relay. It forwards SDP and ICE messages only; media never
/// passes through this server. One publisher is allowed per registered device.
/// </summary>
public sealed class SignalingBroker
{
    private const int MaxMessageBytes = 64 * 1024;
    private readonly ConcurrentDictionary<Guid, ClientSession> _publishers = new();
    private readonly ConcurrentDictionary<string, ClientSession> _viewers = new();
    private readonly object _editorLock = new();
    private readonly Dictionary<Guid, string> _editorOwners = new();

    public async Task HandleClientAsync(
        Guid deviceId,
        string role,
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var session = new ClientSession(Guid.NewGuid().ToString("N"), deviceId, role, socket);
        bool added;
        if (role == "publisher")
        {
            added = _publishers.TryAdd(deviceId, session);
        }
        else
        {
            lock (_editorLock)
            {
                added = _viewers.TryAdd(session.Id, session);
                if (added && !_editorOwners.ContainsKey(deviceId))
                {
                    _editorOwners[deviceId] = session.Id;
                    session.CanEdit = true;
                }
            }
        }

        if (!added)
        {
            await SendAsync(session, new { type = "error", message = "A publisher is already connected for this device." }, cancellationToken);
            await CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Publisher already connected", cancellationToken);
            return;
        }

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
                (type is "offer" or "camera_catalog" or "camera_selected" or "camera_error" or "camera_unavailable" or "camera_available" or "viewer_rejected" or "viewer_error" or "quality_updated") &&
                _viewers.TryGetValue(targetId, out var viewer) && viewer.DeviceId == sender.DeviceId)
                target = viewer;
            else if (sender.Role == "viewer" &&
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
                await SendAsync(sender, new { type = "error", message = "Invalid signaling target or message direction." }, cancellationToken);
                continue;
            }

            var forwarded = new Dictionary<string, object?>
            {
                ["type"] = type,
                ["from"] = sender.Id
            };

            foreach (var field in new[] { "sdp", "candidate", "sdpMid", "sdpMLineIndex", "cameraId", "cameras", "quality", "message", "rttMs", "lossPercent" })
            {
                if (root.TryGetProperty(field, out var value))
                    forwarded[field] = JsonElementToObject(value);
            }

            await SendAsync(target, forwarded, cancellationToken);
        }
    }

    private async Task DisconnectAsync(ClientSession session)
    {
        if (session.Role == "publisher")
        {
            if (_publishers.TryGetValue(session.DeviceId, out var currentPublisher) && ReferenceEquals(currentPublisher, session))
                _publishers.TryRemove(session.DeviceId, out _);
            foreach (var viewer in GetViewers(session.DeviceId))
                await TrySendAsync(viewer, new { type = "publisher_disconnected" });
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
                        promoted = GetViewers(session.DeviceId).OrderBy(viewer => viewer.ConnectedAt).FirstOrDefault();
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

        // Keep the semaphore alive: concurrent sends may still release it after disconnect.
    }

    private IEnumerable<ClientSession> GetViewers(Guid deviceId) =>
        _viewers.Values.Where(viewer => viewer.DeviceId == deviceId).ToArray();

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

    private sealed class ClientSession(string id, Guid deviceId, string role, WebSocket socket)
    {
        public string Id { get; } = id;
        public Guid DeviceId { get; } = deviceId;
        public string Role { get; } = role;
        public WebSocket Socket { get; } = socket;
        public DateTimeOffset ConnectedAt { get; } = DateTimeOffset.UtcNow;
        public bool CanEdit { get; set; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }
}
