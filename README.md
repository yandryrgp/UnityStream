# Streaming Unity

**Versión actual:** `3.0.0`  
**Rama de desarrollo:** `feature/blue-hybrid-redesign`

Sistema de supervisión y transmisión de vídeo desde aplicaciones Unity 6 hacia clientes web y de escritorio. El servidor coordina el registro de emisores y la señalización; el vídeo se transporta directamente mediante WebRTC.

## Solución y componentes

| Proyecto | Tecnología | Responsabilidad |
|---|---|---|
| `UnityStream.Server` | ASP.NET Core / .NET 8 | API HTTP, registro de dispositivos, señalización WebSocket y alojamiento de páginas web. |
| `UnityStream.Client` | Unity 6 / C# / Unity WebRTC | Paquete UPM que registra el emisor, captura cámaras y negocia sesiones WebRTC. |
| `UnityStream.Desktop` | WPF / .NET 8 / WebView2 | Aplicación de escritorio principal para supervisar emisores y abrir transmisiones. |
| `UnityStream.WinForms` | Windows Forms / .NET 8 / WebView2 | Cliente de escritorio alternativo con vista individual y multistream. |
| `UnityStream.Shared` | .NET 8 | Biblioteca de contratos y tipos compartidos entre proyectos .NET. |
| `Examples/WindowsForms` | Windows Forms / .NET 8 | Ejemplo mínimo de integración. |
| `Examples/Unity` | Unity 6 | Guía y recursos de integración del paquete. |

## Páginas web alojadas por el servidor

Las páginas son aplicaciones independientes dentro de `UnityStream.Server/wwwroot`. No son copias de un mismo index: cada una tiene un propósito y una ruta pública.

| Ruta | Archivo | Función |
|---|---|---|
| `/` | `wwwroot/index.html` | Dashboard de emisores y acceso a las transmisiones. |
| `/profile/` | `wwwroot/profile/index.html` | Monitor técnico de dispositivos, sesiones, métricas y eventos. |
| `/viewer/` | `wwwroot/viewer/index.html` | Reproductor WebRTC y herramientas de supervisión/editor remoto. |

Consulta [la guía de páginas web](docs/web-pages.md) antes de modificar rutas, referencias o recursos compartidos.

## Estructura del repositorio

```text
UnityStream/
├── UnityStream.Server/       # API, señalización y frontend web
├── UnityStream.Client/       # Paquete UPM para Unity
├── UnityStream.Desktop/      # Cliente WPF
├── UnityStream.WinForms/     # Cliente Windows Forms
├── UnityStream.Shared/       # Contratos compartidos
├── Examples/                 # Ejemplos de integración
├── docs/                     # Arquitectura, guías y mantenimiento
├── .github/workflows/        # Automatización CI
├── .editorconfig              # Convenciones de formato
└── UnityStream.slnx           # Solución .NET
```

## Requisitos

- .NET SDK 8 para servidor y clientes Windows.
- Windows para compilar y ejecutar los proyectos WPF/Windows Forms.
- Unity 6 (6000.0) para integrar el paquete UPM.
- Paquete `com.unity.webrtc` 3.0.0, declarado como dependencia del cliente Unity.
- Runtime de Microsoft Edge WebView2 para las aplicaciones de escritorio.

## Ejecutar

Servidor:

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

La configuración de desarrollo actual utiliza `http://localhost:5080`.

Cliente WPF:

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

Cliente Windows Forms:

```powershell
dotnet run --project .\UnityStream.WinForms\UnityStream.WinForms.csproj
```

Ejemplo Windows Forms:

```powershell
dotnet run --project .\Examples\WindowsForms\UnityStream.Example.WinForms.csproj
```

## Flujo de comunicación

1. Unity registra el dispositivo y envía heartbeats por HTTP.
2. Unity abre un WebSocket como publisher.
3. El visor abre un WebSocket como viewer.
4. El servidor enruta mensajes de señalización SDP/ICE entre ambos extremos.
5. Unity y el visor establecen una conexión WebRTC directa para el vídeo y los canales de datos.

El servidor no recibe ni retransmite el contenido multimedia.

## Documentación

- [Índice de documentación](docs/README.md)
- [Arquitectura técnica](docs/technical-architecture.md)
- [Organización del código y convenciones](docs/code-organization.md)
- [Mapa de páginas web](docs/web-pages.md)
- [Guía del visor](docs/viewer-guide.md)
- [Auditoría y estado de validación](docs/audit-status.md)
- [Ejemplos](Examples/README.md)

## Estado y limitaciones

El repositorio conserva un punto de referencia estable en la rama `stable`, con la documentación y las mejoras de organización descritas en [línea base estable](docs/stable-baseline.md). El desarrollo continúa en ramas de trabajo; los cambios posteriores no forman parte de esa referencia hasta que se validen y se promuevan explícitamente.

La solución contiene componentes funcionales, pero no todas las combinaciones de Unity, dispositivos, navegadores y redes han sido validadas. Consulta [auditoría y estado](docs/audit-status.md) antes de distribuir.

**Seguridad:** la configuración actual está pensada para una LAN privada de confianza. Antes de exponer el servicio a redes no confiables se requiere autenticación, autorización, HTTPS/WSS, configuración ICE/STUN/TURN y controles de acceso adecuados.

## Convenciones

- Respeta `.editorconfig` al editar C#, XML, JSON, HTML, CSS, JavaScript y Markdown.
- Mantén separados estructura HTML, estilos CSS y comportamiento JavaScript.
- Documenta contratos públicos C# con comentarios XML.
- No cambies el protocolo de señalización en un solo extremo: revisa Unity, servidor y visor.
- Separa refactorizaciones estructurales de cambios funcionales y valida cada etapa.
