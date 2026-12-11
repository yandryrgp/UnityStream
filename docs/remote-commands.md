# Sistema de comandos remotos

## Alcance

El sistema permite que un visor web envíe comandos al emisor Unity asociado a su sesión de señalización. No añade autenticación ni modifica el transporte multimedia WebRTC.

## Flujo

1. El visor genera un identificador único para el comando y envía un mensaje WebSocket `command` dirigido al publisher.
2. `SignalingBroker` comprueba que el visor y el publisher pertenecen al mismo dispositivo y reenvía el mensaje.
3. `UnityStreamClient` procesa el comando en el hilo principal de Unity.
4. El emisor devuelve `command_result` con el mismo identificador, nombre, estado y resultado/error.
5. El visor presenta la respuesta.

## Comandos implementados

| Nombre | Comportamiento |
|---|---|
| `get_status` | Devuelve Device ID, estado de conexión, espectadores conectados y cámaras activas. |
| `pause_stream` | Pausa el vídeo para el visor que envió el comando, conservando la conexión WebRTC. |
| `resume_stream` | Reanuda el vídeo para ese visor. |
| `reconnect` | Solicita la reconexión del emisor con el servidor. |
| `select_camera` | Selecciona la cámara indicada mediante `cameraId`. |
| `set_quality` | Aplica el perfil indicado mediante `quality`. |

## Contrato de mensajes

Solicitud:

```json
{
  "type": "command",
  "targetId": "publisher-connection-id",
  "commandId": "unique-command-id",
  "commandName": "get_status"
}
```

Respuesta:

```json
{
  "type": "command_result",
  "targetId": "viewer-connection-id",
  "commandId": "unique-command-id",
  "commandName": "get_status",
  "status": "executed",
  "result": "{...}",
  "error": ""
}
```

Los estados de respuesta de esta primera versión son `executed` y `error`. El visor muestra el envío como pendiente mientras espera la respuesta. No se persiste un historial de comandos: el seguimiento es por identificador durante la sesión conectada.

## Límites y validación pendiente

- El sistema utiliza la sesión WebSocket existente; no se añaden cuentas, contraseñas ni tokens.
- Los comandos sólo se enrutan entre sesiones asociadas al mismo Device ID.
- No se permite ejecutar código arbitrario ni comandos de sistema operativo.
- El historial todavía no es persistente.
- Deben probarse los comandos con un Unity real, varios visores simultáneos y desconexiones durante la ejecución.
- Esta implementación no sustituye la necesidad de HTTPS/WSS y controles de acceso antes de exponer el servidor a redes no confiables.
