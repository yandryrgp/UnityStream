# UnityStream authentication and roles

## Roles

- `Administrator`: full Dashboard and viewer controls, including camera/quality, statistics, commands and remote scene editor.
- `Viewer`: Dashboard grid and video only. The server rejects command, camera, quality and editor signaling messages from this role.
- `Publisher`: Unity client connection authenticated with a shared private key. It is not a browser login role.

## Initial accounts

The sample `appsettings.json` contains:

- `admin / admin123` (Administrator)
- `viewer / ver123` (Viewer)

Change both passwords before exposing the service outside a trusted development network. They are sample credentials stored in configuration, not a production user store.

## Publisher key

The `Security:PublisherKey` setting is intentionally empty in the repository. Configure a unique random value on the server, preferably through an environment variable:

PowerShell (abre la consola como Administrador para usar el ámbito Machine):

```powershell
$bytes = New-Object byte[] 32
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
[Environment]::SetEnvironmentVariable("Security__PublisherKey", $key, "Machine")
Write-Host "Publisher Key para copiar al Inspector de Unity: $key"
```

Restart the server after setting the environment variable. Copy the same value into the **Publisher Key** field on every UnityStreamClient component in Unity. The client sends it in the `X-UnityStream-Publisher-Key` header for device registration, heartbeat and WebSocket signaling.

Do not commit a real publisher key or production passwords to Git.

## Protected routes

- `POST /api/auth/login`, `GET /api/auth/me`, `POST /api/auth/logout`
- `GET /api/devices`: authenticated users
- `GET /api/profile/metrics` and `DELETE /api/devices/{id}`: Administrator
- `/ws/signaling?role=viewer&deviceId=...`: authenticated cookie; role is read from the signed-in server identity.
- `/ws/signaling?role=publisher&deviceId=...`: requires the publisher key header.
- Device registration and heartbeat also require the publisher key.

The browser uses an HttpOnly, SameSite=Strict authentication cookie. The role query parameter passed to the iframe only helps select its initial presentation; the server-side cookie claim is authoritative.

## Deployment

Use HTTPS/WSS in production. Configure a persistent ASP.NET Core Data Protection key ring when running multiple server instances or containers so authentication cookies remain valid across restarts and instances. Store passwords and the publisher key in environment variables or a secret store for production.
