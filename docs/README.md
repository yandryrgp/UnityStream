# UnityStream · Documentación técnica

Documentación de la rama \`feature/remote-scene-placement\`, versión de referencia 0.12.0.

## Guía de arquitectura y estado

| Documento | Contenido |
|---|---|
| [Arquitectura técnica](technical-architecture.md) | Componentes, tecnologías, comunicación, emisor, servidor, visor y límites. |
| [Auditoría del estado actual](audit-status.md) | Hallazgos verificados, correcciones y validaciones pendientes. |
| [Manual del dashboard y visor web](viewer-guide.md) | Supervisión, multicámara, grabación, reproducción, anotaciones y responsive. |
| [Manual de UnityStream.WinForms](winforms-client-guide.md) | Instalación, inventario, visor individual y multistream. |

## Manuales de implementación

| Documento | Audiencia | Contenido |
|---|---|---|
| [Servidor — instalación y operación](server-guide.md) | Administradores y backend | Instalación, configuración, API, WebSocket, red, seguridad y diagnóstico. |
| [Cliente Unity 6 — integración y desarrollo](unity-client-guide.md) | Desarrolladores Unity | Instalación UPM, cámaras, perfiles, API pública y diagnóstico. |
| [Editor remoto de escena](remote-scene-editor.md) | Desarrolladores Unity y frontend | Prefabs permitidos, cámaras auxiliares, colocación, transformación y permisos. |
| [Protocolo de señalización](signaling-protocol.md) | Backend y WebRTC | Mensajes SDP, ICE y ciclo de conexión. |
| [Configuración rápida del emisor](unity-client-setup.md) | Integradores Unity | Configuración inicial de la escena y cámaras. |

## Alcance y exclusiones

Esta documentación cubre \`UnityStream.Server\`, \`UnityStream.Client\`, \`UnityStream.WinForms\` y el contenido web asociado.

Se excluyen expresamente \`UnityStream.Desktop\`, \`UnityStream.Example.WinForms\` y \`UnityStream.Shared\`.

## Fuente de referencia

- Rama auditada: \`feature/remote-scene-placement\`
- Commit auditado: \`e6ac4088bbe014137cd11daa8157b5b90fbe0969\`
- Versión de referencia: \`0.12.0\`

La rama auditada estaba 248 commits por delante de \`master\` en el momento de la inspección. No asumas que todas las funciones documentadas aquí están incluidas en \`master\` o \`v1.0-stable\`.

## Criterios de mantenimiento

- Describir la implementación real y separar los objetivos futuros.
- Actualizar el manual del componente afectado cuando cambie su API o comportamiento.
- Mantener sincronizadas las versiones declaradas en los manuales y manifests.
- Documentar limitaciones, requisitos de red y validación pendiente.
