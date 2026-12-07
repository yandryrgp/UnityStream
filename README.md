# UnityStream

Sistema LAN para transmitir una cámara de una aplicación Unity 6 hacia una consola de supervisión WPF.

## Estructura

```text
UnityStream/
├── UnityStream.Server/    # ASP.NET Core .NET 8: API y señalización WebSocket
├── UnityStream.Desktop/   # Consola WPF .NET 8 + WebView2
├── UnityStream.Shared/    # Contratos compartidos
├── UnityStream.Client/    # Paquete UPM: registro y publisher WebRTC
├── docs/                  # Arquitectura, protocolo y configuración
└── .github/workflows/     # Compilación automática Windows/.NET 8
```

## Funcionalidad desarrollada

- API de registro, heartbeat, listado y eliminación de emisores.
- Registro de dispositivos en memoria con acceso sincronizado.
- Dashboard WPF con actualización automática.
- Acción **Ver vídeo** por dispositivo que abre una ventana WebView2.
- Relay WebSocket para mensajes SDP offer/answer e ICE candidates.
- Reproductor web con `RTCPeerConnection`.
- Cliente Unity para registrar el emisor, capturar una cámara y negociar una conexión WebRTC.
- El vídeo se transmite directamente entre Unity y WebView2; el servidor no procesa medios.

## Ejecutar el servidor

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Perfil HTTP de desarrollo: `http://localhost:5080`; Swagger: `http://localhost:5080/swagger`.

## Ejecutar la consola WPF

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

Conecta con la URL del servidor y utiliza **Ver vídeo** en la fila del emisor.

## Configurar Unity 6

Consulta [docs/unity-client-setup.md](docs/unity-client-setup.md). Resumen:

1. Instala `UnityStream.Client/package.json` desde Package Manager > Add package from disk.
2. Añade `UnityStreamClient` y `UnityStreamPublisher` a un GameObject.
3. Asigna la cámara que se transmitirá.
4. Configura la IP LAN del servidor en ambos componentes.
5. Inicia el servidor, ejecuta Unity y abre **Ver vídeo** desde WPF.

## Documentación

- [Protocolo de señalización](docs/signaling-protocol.md)
- [Configuración del emisor Unity 6](docs/unity-client-setup.md)

## Estado y validación pendiente

- [x] API de dispositivos.
- [x] Dashboard WPF y WebView2.
- [x] Relay WebSocket de señalización.
- [x] Receptor WebRTC en navegador.
- [x] Primer publisher Unity con captura de cámara y SDP/ICE.
- [x] Compilación CI de Server y WPF confirmada en GitHub Actions.
- [ ] Prueba real Editor Unity 6000.0 + build Windows.
- [ ] Prueba de red con 4–10 emisores.
- [ ] Emparejamiento/autenticación y controles de acceso.
- [ ] Escalado de varios espectadores por emisor.

## Dependencia WebRTC

El cliente fija `com.unity.webrtc 3.0.0`, cuyo manifest declara Unity 6000.0. El repositorio oficial de Unity marca el paquete como deprecated y recomienda evaluar Unity Render Streaming. Se utiliza aquí como base de prototipo para validar el flujo con el Editor 6000.0 existente; no debe considerarse una dependencia de producción sin pruebas y una decisión de mantenimiento explícita.

Referencias oficiales:
- [Unity WebRTC](https://github.com/Unity-Technologies/com.unity.webrtc)
- [Unity Render Streaming](https://github.com/Unity-Technologies/UnityRenderStreaming)
- [WebView2 en WPF](https://learn.microsoft.com/microsoft-edge/webview2/platforms/wpf)

## Seguridad y red

La versión actual no incorpora autenticación; debe utilizarse solo en una LAN privada de confianza. Restringe TCP 5080 a la subred privada. El tráfico de vídeo WebRTC utiliza puertos UDP dinámicos negociados mediante ICE y no pasa por TCP 5080. Añadir emparejamiento, autorización, HTTPS/WSS y configuración TURN antes de exponer el sistema a redes no confiables.
