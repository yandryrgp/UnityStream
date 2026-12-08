# WebRTC signaling protocol

The signaling endpoint is:

`ws://<server-host>:5080/ws/signaling?role=<publisher|viewer>&deviceId=<guid>`

The device must already be registered through `POST /api/devices/register`.

## Connection lifecycle

- A Unity build connects as `publisher`.
- The WPF WebView2 viewer connects as `viewer`.
- One publisher connection is allowed per device. Multiple viewer sessions can connect to that publisher.
- The publisher creates an independent `RTCPeerConnection` for each viewer, identified by the viewer connection ID. SDP and ICE messages are routed to the matching peer.
- The Unity publisher captures the camera track once and attaches that track to each viewer peer connection. A viewer disconnect only closes its own peer; the capture track is released when the last viewer disconnects.
- The server sends a `hello` message with the connection ID.
- The server forwards signaling messages only. It does not receive, decode, relay, or record media.

## Messages

Publisher to viewer:

```json
{ "type": "offer", "targetId": "<viewer-connection-id>", "sdp": "<SDP>" }
{ "type": "ice", "targetId": "<viewer-connection-id>", "candidate": "<candidate>", "sdpMid": "0", "sdpMLineIndex": 0 }
```

Viewer to publisher:

```json
{ "type": "pause_stream", "targetId": "<publisher-connection-id>" }
{ "type": "resume_stream", "targetId": "<publisher-connection-id>" }
```

The viewer sends `pause_stream` when it focuses one device in a multi-view dashboard. Unity replaces only that viewer's RTP sender track with `null` and releases that viewer's camera-capture reference while preserving the peer connection. `resume_stream` reacquires the selected camera and replaces the sender track. These controls are scoped to one viewer connection; other viewers continue receiving video.

```json
{ "type": "answer", "targetId": "<publisher-connection-id>", "sdp": "<SDP>" }
{ "type": "ice", "targetId": "<publisher-connection-id>", "candidate": "<candidate>", "sdpMid": "0", "sdpMLineIndex": 0 }
```

Server events:

- `hello`: connection established.
- `viewer_connected`: a viewer joined; sent to publisher.
- `publisher_connected`: publisher is available; sent to viewer.
- `waiting_for_publisher`: viewer connected before publisher.
- `viewer_disconnected` / `publisher_disconnected`: peer disconnected.
- `error`: invalid target or message direction.

## Current implementation boundary

The Unity publisher now maintains one peer session per viewer and a shared camera capture track. ICE candidates are queued independently until the corresponding remote description is applied. This enables concurrent viewers at the signaling and client architecture level.

The target of 4–10 viewers is not yet a measured capacity guarantee. Run simultaneous viewer tests in the Unity Editor and a Windows build, measure CPU/GPU/network usage and frame rate, and adjust capture resolution/bitrate before treating that range as supported in production. The end-to-end video path still requires an actual Editor/build test on Unity 6000.0 and Windows.

## LAN and ICE

The initial receiver uses an empty ICE server list. This is suitable for the first same-LAN test where host candidates can reach one another. Add STUN/TURN configuration only when the network topology requires it. TURN is not part of this initial LAN-only scope.

## Security

This prototype has no authentication. Anyone who can reach the private LAN service and knows a registered device GUID may attempt to join as a viewer. Add pairing tokens, authorization, connection limits, and HTTPS/WSS before using on an untrusted network.
