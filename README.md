# UnityStream

Sistema LAN para supervisar aplicaciones Unity 6 y preparar la visualización de sus cámaras en una consola WPF.

## Estructura

```text
UnityStream/
├── UnityStream.Server/    # ASP.NET Core .NET 8: API y relay de señalización WebSocket
├── UnityStream.Desktop/   # Consola WPF .NET 8 + WebView2
├── UnityStream.Shared/    # Contratos compartidos
├── UnityStream.Client/    # Paquete UPM para Unity 6 (registro/heartbeat)
└── docs/                  # Arquitectura y protocolo
```

## Funcionalidad implementada

- API de registro, heartbeat, listado y eliminación de emisores.
- Registro de dispositivos en memoria con acceso sincronizado.
- Dashboard WPF con actualización automática de dispositivos.
- Relay WebSocket para señalización WebRTC: SDP offer/answer e ICE candidates.
- Reproductor HTML5/WebRTC servido por ASP.NET Core.
- WPF puede abrir el reproductor integrado con WebView2 para un emisor seleccionado.
- Cliente Unity registra el dispositivo y mantiene su presencia mediante heartbeat.

## Ejecutar el servidor

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Perfil HTTP de desarrollo: `http://localhost:5080`; Swagger: `http://localhost:5080/swagger`.

La página de prueba del reproductor se sirve en `http://localhost:5080/viewer/` y requiere `?deviceId=<guid>`.

## Ejecutar la consola

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

Introduce la URL del servidor y pulsa **Conectar**. Usa **Ver vídeo** en una fila para abrir el reproductor de ese emisor.

## Instalar el cliente Unity 6

1. Abre **Window > Package Management > Package Manager**.
2. Pulsa **+ > Add package from disk**.
3. Selecciona `UnityStream.Client/package.json`.
4. Añade **UnityStreamClient** a un GameObject de la escena.
5. Configura la URL LAN del servidor (no uses `localhost` desde otro equipo).

El cliente actual registra el emisor y envía heartbeats. La captura y publicación de vídeo desde Unity aún no está integrada.

## Estado

- [x] API de administración de emisores.
- [x] Dashboard WPF y apertura de ventana WebView2.
- [x] Relay WebSocket de señalización y reproductor receptor HTML/WebRTC.
- [ ] Cliente Unity publisher: captura de cámara, PeerConnection, SDP e ICE.
- [ ] Prueba integrada de vídeo en LAN.
- [ ] Prueba de carga de 4–10 emisores.

## Nota sobre la dependencia WebRTC de Unity

La implementación de captura Unity debe fijar una versión compatible con el Editor del proyecto. El paquete oficial `com.unity.webrtc` ha sido marcado como deprecated por Unity; Unity recomienda evaluar Unity Render Streaming, pero su documentación pública de compatibilidad no declara Unity 6 en la tabla actual. Por ello no se añade a ciegas una dependencia que pueda romper tu proyecto Unity 6000.0.

Referencias:
- [Unity WebRTC package](https://github.com/Unity-Technologies/com.unity.webrtc)
- [Unity Render Streaming](https://github.com/Unity-Technologies/UnityRenderStreaming)

## Seguridad

Esta versión no incorpora autenticación y mantiene los dispositivos solo en memoria. Utilizar únicamente en una LAN privada de confianza hasta implementar autenticación, autorización, emparejamiento de espectadores y HTTPS/WSS.
