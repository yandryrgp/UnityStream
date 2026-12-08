# Ejemplos de integración

Esta carpeta contiene proyectos mínimos para integrar UnityStream desde aplicaciones de escritorio y desde Unity.

## Requisitos

- Windows 10/11
- .NET 8 SDK
- Servidor UnityStream ejecutándose (por defecto `http://localhost:5080`)
- WebView2 Runtime instalado
- Para Unity: Unity 6 y el paquete `UnityStream.Client`

## Ejemplos

| Tecnología | Proyecto | Función |
|---|---|---|
| WPF | `WPF/UnityStream.Example.Wpf.csproj` | Lista emisores y abre el visor WebRTC |
| Windows Forms | `WindowsForms/UnityStream.Example.WinForms.csproj` | Lista emisores y abre el visor WebRTC |
| Unity 6 | `Unity/README.md` | Publica la cámara de una escena |

## Ejecutar WPF

```powershell
dotnet run --project .\Examples\WPF\UnityStream.Example.Wpf.csproj
```

## Ejecutar Windows Forms

```powershell
dotnet run --project .\Examples\WindowsForms\UnityStream.Example.WinForms.csproj
```

En ambos clientes, escribe la URL del servidor, pulsa **Conectar** y selecciona **Ver vídeo**. El visor reutiliza la página WebRTC alojada por UnityStream.Server; el vídeo no se retransmite a través de la API HTTP.

## Configurar Unity

Sigue [Unity/README.md](Unity/README.md). Configura la misma URL del servidor en el emisor y en los clientes de escritorio.

> Estos ejemplos son demostrativos. El servidor actual no incorpora autenticación y debe permanecer en una LAN privada de confianza.
