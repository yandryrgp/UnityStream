# UnityStream authentication and roles

## Roles

- `Administrator`: acceso completo al Dashboard y a los controles del visor, incluidas cámaras, calidad, estadísticas, comandos y editor remoto de escena.
- `Viewer`: acceso a la visualización y al vídeo, sin controles administrativos.
- `Publisher`: conexión del cliente Unity emisor. No necesita una cuenta ni una clave adicional.

## Initial accounts

El archivo `appsettings.json` incluye estas cuentas de ejemplo:

- `admin / admin123` (Administrator)
- `viewer / ver123` (Viewer)

Puedes cambiar los nombres y contraseñas directamente en `Authentication:Users` dentro de `appsettings.json`.

## Simple connection model

Unity registra el dispositivo, envía los heartbeats y abre la señalización WebSocket sin configurar claves adicionales. El cliente Unity solo necesita la URL del servidor.

El acceso al Dashboard sí requiere iniciar sesión. El servidor utiliza una cookie HttpOnly para identificar al usuario y aplica el rol desde la sesión; el parámetro de rol de la URL del visor solo determina la presentación inicial y no concede permisos.

Esta configuración prioriza la sencillez de uso en una red de confianza. El emisor Unity no tiene una credencial propia: cualquier equipo que pueda alcanzar el servidor puede intentar registrar un emisor.

## Protected routes

- `POST /api/auth/login`, `GET /api/auth/me`, `POST /api/auth/logout`
- `POST /api/devices/register` y `POST /api/devices/{id}/heartbeat`: registro y presencia del emisor Unity.
- `GET /api/devices`: usuarios autenticados.
- `GET /api/profile/metrics` y `DELETE /api/devices/{id}`: solo Administrator.
- `/ws/signaling?role=publisher&deviceId=...`: conexión Unity sin clave adicional.
- `/ws/signaling?role=viewer&deviceId=...`: requiere cookie de sesión; el rol procede de la identidad autenticada del servidor.

La cookie de sesión tiene una duración de ocho horas y se renueva mientras se utiliza.

## Deployment

Para una red local de confianza, esta configuración permite conectar Unity sin pasos de configuración adicionales. Si el servidor se expone a Internet, utiliza HTTPS/WSS y cambia las contraseñas de ejemplo.
