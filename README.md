# UnityStream

Sistema LAN para transmitir vídeo de una aplicación Unity 6 hacia clientes de supervisión de escritorio.

## Estructura

```text
UnityStream/
├── UnityStream.Server/    # ASP.NET Core .NET 8: API y señalización WebSocket
├── UnityStream.Desktop/   # Aplicación WPF + WebView2
├── UnityStream.WinForms/  # Aplicación independiente Windows Forms + WebView2
├── UnityStream.Shared/    # Contratos compartidos
├── UnityStream.Client/    # Paquete UPM: registro y publisher WebRTC
├── Examples/
│   ├── WindowsForms/      # Ejemplo mínimo de integración Windows Forms
│   └── Unity/             # Guía de integración Unity 6
├── docs/                  # Arquitectura, protocolo y configuración
└── .github/workflows/     # Compilación automática Windows/.NET 8
```

## Funcionalidad

- API de registro, heartbeat, listado y eliminación de emisores.
- Aplicación WPF y aplicación independiente Windows Forms para visualizar dispositivos.
- Multistream en WinForms: selección de varios emisores y panel de reproducción simultánea.
- Relay WebSocket para mensajes SDP offer/answer e ICE candidates.
- Reproductor web con `RTCPeerConnection`.
- Cliente Unity para registrar el emisor, publicar cámaras de captura dedicadas (separadas de la cámara de gameplay) y negociar sesiones WebRTC independientes por espectador.
- En el dashboard, al ampliar un cliente se pausa el vídeo de los demás únicamente para ese espectador; al restaurar la vista múltiple, se reanuda la recepción sin afectar a otros espectadores.
- Herramientas de Editor Unity: panel de control, Inspector personalizado y generador de prefabs reutilizables de cámara.
- Ejemplo independiente de integración Windows Forms y guía para Unity 6.
- El vídeo se transmite directamente entre Unity y WebView2; el servidor no procesa medios.

## Ejecutar el servidor

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Perfil HTTP de desarrollo: `http://localhost:5080`; Swagger: `http://localhost:5080/swagger`.

## Ejecutar la aplicación WPF oficial

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

## Ejecutar el ejemplo Windows Forms

```powershell
dotnet run --project .\Examples\WindowsForms\UnityStream.Example.WinForms.csproj
```

## Configurar Unity 6

Consulta el [manual oficial del cliente Unity 6](docs/unity-client-guide.md) para instalar el paquete UPM, registrar cámaras, configurar la conexión, perfiles de streaming y utilizar la API pública.

Resumen:
1. Instala `UnityStream.Client/package.json` desde Package Manager > Add package from disk.
2. Añade un único componente `UnityStreamClient` a un GameObject.
3. Registra las cámaras desde el Inspector y elige la cámara predeterminada.
4. Configura la URL LAN de UnityStream.Server.
5. Inicia el servidor y ejecuta la escena.

La publicación está integrada en `UnityStreamClient`; no agregues un componente separado `UnityStreamPublisher`.

## Documentación oficial

- [Índice de documentación](docs/README.md)
- [Manual del servidor](docs/server-guide.md)
- [Manual del cliente Unity 6](docs/unity-client-guide.md)
- [Protocolo de señalización](docs/signaling-protocol.md)
- [Ejemplos de integración](Examples/README.md)

## Estado y validación

- [x] API de dispositivos.
- [x] Aplicación principal WPF y WebView2.
- [x] Relay WebSocket de señalización.
- [x] Receptor WebRTC en navegador.
- [x] Publisher Unity con captura compartida y una conexión WebRTC independiente por espectador.
- [x] Ejemplo mínimo Windows Forms.
- [x] Aplicación independiente Windows Forms con vista individual y multistream (pendiente de validación de compilación y ejecución).
- [x] Guía de integración Unity 6.
- [ ] Prueba real Editor Unity 6000.0 + build Windows.
- [ ] Prueba de red con 4–10 emisores.
- [ ] Emparejamiento/autenticación y controles de acceso.
- [ ] Validación de 4–10 espectadores simultáneos y medición de rendimiento.

## Dependencia WebRTC

El cliente fija `com.unity.webrtc 3.0.0`, cuyo manifest declara Unity 6000.0. El paquete está deprecated por Unity; evalúa Unity Render Streaming para una futura versión de producción.

Referencias:
- [Unity WebRTC](https://github.com/Unity-Technologies/com.unity.webrtc)
- [Unity Render Streaming](https://github.com/Unity-Technologies/UnityRenderStreaming)
- [WebView2 en WPF](https://learn.microsoft.com/microsoft-edge/webview2/platforms/wpf)

## Seguridad y red

La versión actual no incorpora autenticación; debe utilizarse solo en una LAN privada de confianza. Restringe TCP 5080 a la subred privada. El tráfico de vídeo WebRTC utiliza puertos UDP dinámicos negociados mediante ICE y no pasa por TCP 5080. Añade emparejamiento, autorización, HTTPS/WSS y configuración TURN antes de exponer el sistema a redes no confiables.
