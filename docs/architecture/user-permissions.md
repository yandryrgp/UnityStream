# Autenticación y permisos por sesión

## Estado

Implementación inicial del módulo en `feature/remote-scene-placement`.

- Cuentas individuales persistidas en SQLite.
- Contraseñas derivadas con PBKDF2-HMAC-SHA256 (600 000 iteraciones) y sal aleatoria.
- Sesiones vinculadas a un dispositivo y a un propietario.
- Asignaciones personalizadas por usuario y sesión.
- Cookie de autenticación HttpOnly, SameSite=Strict, con expiración de 12 horas.
- La conexión WebSocket del visor exige una cuenta autenticada y una asignación activa.
- Unity recibe los permisos del visor a través de la señalización y verifica cada comando del editor remoto.
- Revocar o reducir permisos actualiza el control activo sin cerrar la transmisión cuando el usuario conserva acceso de vídeo.

## Primer arranque

La primera cuenta se crea mediante el flujo de inicialización que aparece en el visor. Realiza este primer arranque en una red de confianza antes de exponer el servidor a otros usuarios: quien cree la primera cuenta obtiene la propiedad inicial. El endpoint `POST /api/auth/bootstrap` solo funciona mientras no exista ninguna cuenta. Esa cuenta será el propietario de las sesiones que cree.

El propietario abre la transmisión del dispositivo. Si no existe una sesión, el visor permite crearla. La base de datos se crea por defecto en:

- Windows: `%LOCALAPPDATA%/UnityStream/unitystream-access.db`
- Otros sistemas: ubicación equivalente de `Environment.SpecialFolder.LocalApplicationData`.

Se puede configurar otra ubicación mediante `AccessControl:DatabasePath` en `appsettings.json`. El directorio debe ser escribible por la identidad que ejecuta el servidor y debe estar incluido en las copias de seguridad del servidor.

## API

| Método | Ruta | Uso |
|---|---|---|
| GET | `/api/auth/bootstrap/status` | Saber si se necesita crear el primer propietario |
| POST | `/api/auth/bootstrap` | Crear el primer propietario |
| POST | `/api/auth/login` | Iniciar sesión |
| POST | `/api/auth/logout` | Revocar la sesión de autenticación actual |
| GET | `/api/auth/me` | Consultar la identidad autenticada |
| POST | `/api/sessions` | Crear una sesión para un dispositivo registrado |
| GET | `/api/sessions/by-device/{deviceId}` | Consultar la sesión asociada al dispositivo |
| GET | `/api/sessions/by-device/{deviceId}/access` | Comprobar el acceso del usuario actual |
| GET | `/api/sessions/{sessionId}/users` | Listar asignaciones (solo propietario) |
| POST | `/api/sessions/{sessionId}/users` | Crear o actualizar una asignación (solo propietario) |
| DELETE | `/api/sessions/{sessionId}/users/{userId}` | Revocar el acceso (solo propietario) |
| GET | `/api/sessions/{sessionId}/audit` | Consultar auditoría de administración (solo propietario) |

Los endpoints de autenticación utilizan una cookie protegida por el navegador; no se devuelve el token de sesión a JavaScript. Las operaciones mutables comprueban el encabezado Origin cuando está presente.

## Permisos reconocidos

Los identificadores son sensibles a mayúsculas y minúsculas:

- `editor.view`
- `editor.catalog.view` (el acceso al catálogo también se controla mediante `CanViewCommandCatalog`)
- `object.place`
- `object.select`
- `object.move`
- `object.rotate`
- `object.delete`
- `topView.control`
- `topView.follow`
- `camera.switch`
- `stream.quality`

La capacidad `CanViewCommandCatalog` es independiente de los permisos de ejecución. La asignación `CanViewStream` es necesaria para establecer la señalización del visor. El propietario de una sesión tiene acceso completo a esa sesión, no a todas las sesiones del sistema.

## Flujo de autorización

1. El visor inicia sesión y recibe una cookie HttpOnly.
2. El servidor resuelve la sesión del dispositivo y verifica propietario o asignación activa.
3. El servidor rechaza el WebSocket de visor si la identidad no tiene acceso.
4. El servidor entrega al emisor el identificador de usuario, sesión y permisos asociados a ese visor mediante la conexión de señalización.
5. Unity mantiene permisos separados por conexión de espectador. Las actualizaciones de permisos se notifican al emisor mientras su conexión de señalización está activa.
6. `UnityStreamRemoteSceneEditor` comprueba el permiso requerido antes de ejecutar cada comando.
7. Los permisos de cámara y calidad también se verifican en el broker de señalización.

El canal `unitystream-scene-control` existente se conserva. No se crea un canal de datos adicional.

## Revocación y actualización

- Reducir permisos de un usuario conectado actualiza su autorización en el emisor y cierra únicamente el canal de control si ya no tiene permisos de control; el vídeo continúa.
- Revocar la asignación completa cierra la conexión de señalización del visor.
- Si se conceden permisos de control a un usuario que ya estaba conectado sin canal de control, debe reconectar para negociar ese canal. La reconexión no es necesaria para revocar permisos.

## Límites conocidos antes de producción

Esta entrega establece la autenticación de espectadores y la autorización granular del editor, pero no debe considerarse todavía un despliegue endurecido para Internet:

1. La conexión WebSocket del emisor Unity y el registro/heartbeat de dispositivos aún no usan una credencial de dispositivo. Debe añadirse una identidad de emisor y un secreto/credencial rotatoria antes de exponer el servicio públicamente.
2. La seguridad de la señalización depende de TLS/WSS en despliegues remotos. No se debe publicar el servidor en HTTP sin TLS.
3. La ejecución del editor es peer-to-peer por DataChannel. Los registros actuales guardan cambios de cuentas y asignaciones; no reciben automáticamente cada comando ejecutado. Para auditoría central de comandos sería necesario retransmitir eventos de ejecución desde Unity al servidor.
4. Las nuevas concesiones de control a una conexión que no tenía DataChannel requieren reconexión para negociar el canal.
5. Deben ejecutarse compilación, pruebas de integración y pruebas de seguridad en el entorno Unity/.NET objetivo antes de usarlo en producción.

No se han migrado ni alterado las funcionalidades de vídeo, grabación, reproducción ni la lógica de cámaras.
