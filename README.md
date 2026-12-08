# UnityStream

Sistema LAN para transmitir vídeo de una aplicación Unity 6 hacia clientes de supervisión de escritorio.

## Estructura

```text
UnityStream/
├── UnityStream.Server/    # ASP.NET Core .NET 8: API y señalización WebSocket
├── UnityStream.Desktop/   # Consola principal WPF + WebView2
├── UnityStream.Shared/    # Contratos compartidos
├── UnityStream.Client/    # Paquete UPM: registro y publisher WebRTC
├── Examples/
│   ├── WPF/               # Ejemplo independiente WPF
│   ├── WindowsForms/      # Ejemplo independiente Windows Forms
│   └── Unity/             # Guía de integración Unity 6
├── docs/                  # Arquitectura, protocolo y configuración
└── .github/workflows/     # Compilación automática Windows/.NET 8
```

## Funcionalidad

- API de registro, heartbeat, listado y eliminación de emisores.
- Dashboard WPF y ventanas WebView2 para visualizar dispositivos.
- Relay WebSocket para mensajes SDP offer/answer e ICE candidates.
- Reproductor web con `RTCPeerConnection`.
- Cliente Unity para registrar el emisor, capturar una cámara y negociar una conexión WebRTC.
- Ejemplos independientes de integración para WPF y Windows Forms, además de guía para Unity 6.
- El vídeo se transmite directamente entre Unity y WebView2; el servidor no procesa medios.

## Ejecutar el servidor

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Perfil HTTP de desarrollo: `http://localhost:5080`; Swagger: `http://localhost:5080/swagger`.

## Ejecutar la consola principal WPF

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

## Ejecutar los ejemplos

Consulta [Examples/README.md](Examples/README.md).

WPF:
```powershell
dotnet run --project .\Examples\WPF\UnityStream.Example.Wpf.csproj
```

Windows Forms:
```powershell
dotnet run --project .\Examples\WindowsForms\UnityStream.Example.WinForms.csproj
```

Unity 6: consulta [Examples/Unity/README.md](Examples/Unity/README.md).

## Configurar Unity 6

Consulta [docs/unity-client-setup.md](docs/unity-client-setup.md). Resumen:

1. Instala `UnityStream.Client/package.json` desde Package Manager > Add package from disk.
2. Añade `UnityStreamClient` y `UnityStreamPublisher` a un GameObject.
3. Asigna la cámara que se transmitirá.
4. Configura la IP LAN del servidor en ambos componentes.
5. Inicia el servidor, ejecuta Unity y abre **Ver vídeo** desde un cliente de escritorio.

## Documentación

- [Ejemplos de integración](Examples/README.md)
- [Protocolo de señalización](docs/signaling-protocol.md)
- [Configuración del emisor Unity 6](docs/unity-client-setup.md)

## Estado y validación

- [x] API de dispositivos.
- [x] Dashboard WPF y WebView2.
- [x] Relay WebSocket de señalización.
- [x] Receptor WebRTC en navegador.
- [x] Primer publisher Unity con captura de cámara y SDP/ICE.
- [x] Ejemplo WPF independiente.
- [x] Ejemplo Windows Forms independiente.
- [x] Guía de integración Unity 6.
- [ ] Prueba real Editor Unity 6000.0 + build Windows.
- [ ] Prueba de red con 4–10 emisores.
- [ ] Emparejamiento/autenticación y controles de acceso.
- [ ] Escalado de varios espectadores por emisor.

## Dependencia WebRTC

El cliente fija `com.unity.webrtc 3.0.0`, cuyo manifest declara Unity 6000.0. El paquete está deprecated por Unity; evalúa Unity Render Streaming para una futura versión de producción.

Referencias:
- [Unity WebRTC](https://github.com/Unity-Technologies/com.unity.webrtc)
- [Unity Render Streaming](https://github.com/Unity-Technologies/UnityRenderStreaming)
- [WebView2 en WPF](https://learn.microsoft.com/microsoft-edge/webview2/platforms/wpf)

## Seguridad y red

La versión actual no incorpora autenticación; debe utilizarse solo en una LAN privada de confianza. Restringe TCP 5080 a la subred privada. El tráfico de vídeo WebRTC utiliza puertos UDP dinámicos negociados mediante ICE y no pasa por TCP 5080. Añade emparejamiento, autorización, HTTPS/WSS y configuración TURN antes de exponer el sistema a redes no confiables.
