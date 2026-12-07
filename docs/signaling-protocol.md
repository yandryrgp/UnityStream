# WebRTC signaling protocol

The signaling endpoint is:

`ws://<server-host>:5080/ws/signaling?role=<publisher|viewer>&deviceId=<guid>`

The device must already be registered through `POST /api/devices/register`.

## Connection lifecycle

- A Unity build connects as `publisher`.
- The WPF WebView2 viewer connects as `viewer`.
- One publisher connection is allowed per device; multiple viewers can join that publisher.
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

The server relay and browser receiver page are in place. The browser page can complete the receiver side of an SDP offer/answer exchange once a compatible Unity publisher sends an offer. The Unity publisher/media capture is intentionally not marked complete yet.

## LAN and ICE

The initial receiver uses an empty ICE server list. This is suitable for the first same-LAN test where host candidates can reach one another. Add STUN/TURN configuration only when the network topology requires it. TURN is not part of this initial LAN-only scope.

## Security

This prototype has no authentication. Anyone who can reach the private LAN service and knows a registered device GUID may attempt to join as a viewer. Add pairing tokens, authorization, connection limits, and HTTPS/WSS before using on an untrusted network.
