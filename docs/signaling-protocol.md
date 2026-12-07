# WebRTC signaling protocol

The signaling endpoint is:

`ws://<server-host>:5080/ws/signaling?role=<publisher|viewer>&deviceId=<guid>`

The device must already be registered through `POST /api/devices/register`.

## Connection lifecycle

- A Unity build connects as `publisher`.
- The WPF WebView2 viewer connects as `viewer`.
- One publisher connection is allowed per device. The relay can route several viewer sessions, but the current Unity publisher intentionally negotiates only its first active viewer; multi-viewer fan-out is a later scaling task.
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

The server relay, browser receiver page, and first Unity camera publisher are in place. The publisher captures the assigned camera, creates an SDP offer, applies the browser answer, and exchanges ICE candidates. The end-to-end video path still requires an actual Editor/build test on Unity 6000.0 and Windows.

## LAN and ICE

The initial receiver uses an empty ICE server list. This is suitable for the first same-LAN test where host candidates can reach one another. Add STUN/TURN configuration only when the network topology requires it. TURN is not part of this initial LAN-only scope.

## Security

This prototype has no authentication. Anyone who can reach the private LAN service and knows a registered device GUID may attempt to join as a viewer. Add pairing tokens, authorization, connection limits, and HTTPS/WSS before using on an untrusted network.
