# UnityStream · Documentación técnica

Documentación de la rama `feature/remote-scene-placement`, versión de referencia 0.12.0.

## Documentos

| Documento | Contenido |
|---|---|
| [Arquitectura técnica](technical-architecture.md) | Componentes, tecnologías, comunicación, emisor, servidor, visor y límites. |
| [Manual del dashboard y visor web](viewer-guide.md) | Supervisión, multicámara, grabación, reproducción y diseño adaptable. |
| [Organización del código](code-organization.md) | Estructura de carpetas, responsabilidades y convenciones para mantener el proyecto. |
| [Auditoría del estado actual](audit-status.md) | Hallazgos verificados, correcciones documentales y validaciones pendientes. |

## Alcance

Esta documentación cubre el servidor, el cliente Unity y las interfaces web asociadas al sistema Streaming Unity.

Se excluyen expresamente `UnityStream.Desktop`, `UnityStream.Example.WinForms` y `UnityStream.Shared`. No se mantiene un manual independiente de Windows Forms.

## Fuente de referencia

- Rama auditada: `feature/remote-scene-placement`
- Commit auditado: `e6ac4088bbe014137cd11daa8157b5b90fbe0969`
- Versión de referencia: `0.12.0`

La rama auditada estaba 248 commits por delante de `master` en el momento de la inspección. No asumas que todas las funciones documentadas aquí están incluidas en `master` o `v1.0-stable`.

## Criterios de mantenimiento

- Describir la implementación real y separar los objetivos futuros.
- Actualizar la documentación cuando cambie la arquitectura o el comportamiento.
- Mantener sincronizadas las versiones declaradas en los documentos.
- Documentar limitaciones, requisitos de red y validación pendiente.
