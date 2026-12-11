# Documentación de Streaming Unity

Este directorio contiene la documentación técnica y operativa del repositorio completo.

## Guías

| Documento | Qué encontrarás |
|---|---|
| [Arquitectura técnica](technical-architecture.md) | Componentes, tecnologías, flujo de red y responsabilidades. |
| [Organización del código](code-organization.md) | Estructura de carpetas, responsabilidades, formato y criterios de mantenimiento. |
| [Páginas web](web-pages.md) | Diferencias entre Dashboard, Perfil y Visor; rutas y recursos estáticos. |
| [Guía del visor](viewer-guide.md) | Uso de la transmisión, multicámara, grabación, reproducción y editor remoto. |
| [Auditoría del estado](audit-status.md) | Hallazgos, límites conocidos y validaciones pendientes. |
| [Línea base estable](stable-baseline.md) | Alcance del punto de referencia estable, archivos incluidos y validaciones realizadas o pendientes. |
| [Autenticación y permisos por sesión](architecture/user-permissions.md) | Cuentas, propiedad de sesión, permisos granulares, integración WebRTC y límites de seguridad. |

## Alcance

La documentación cubre:

- Servidor ASP.NET Core y sus endpoints.
- Aplicación web alojada en `wwwroot`.
- Paquete UPM para Unity.
- Aplicaciones WPF y Windows Forms.
- Biblioteca compartida y ejemplos de integración.
- Flujo de señalización y transporte WebRTC.

## Criterios de precisión

- La documentación describe la implementación existente, no funciones futuras como si ya estuvieran disponibles.
- Las rutas públicas se documentan junto con su archivo de origen.
- Los cambios del protocolo deben reflejarse en Unity, servidor y visor.
- Las versiones y referencias de commits deben actualizarse solo cuando se verifiquen.
- Si una validación no se ejecutó, debe indicarse expresamente.
