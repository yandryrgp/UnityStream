# UnityStream

Sistema LAN para visualizar en una consola WPF la imagen renderizada de aplicaciones Unity 6.

## Arquitectura
- **UnityStream.Server**: ASP.NET Core .NET 8, registro de emisores y futura señalización WebRTC.
- **UnityStream.Desktop**: consola WPF .NET 8; WebView2 será el receptor de vídeo.
- **UnityStream.Shared**: contratos compartidos.
- **unity/UnityStream.Client**: futuro paquete reutilizable para proyectos Unity.

## Requisitos y alcance inicial
- Unity 6, .NET 8 y Visual Studio 2022.
- LAN, 4–10 emisores, solo visualización (sin control remoto).
- WebRTC para vídeo; el servidor coordina, no transcodifica el vídeo en la primera fase.

## Ejecutar el servidor
```powershell
dotnet run --project .\src\UnityStream.Server\UnityStream.Server.csproj
```
API local: `http://localhost:5080`. Swagger disponible en entorno Development.

## Estado
- [x] Solución y API de registro/heartbeat iniciales.
- [x] Consola WPF inicial.
- [ ] Cliente Unity 6.
- [ ] Señalización y vídeo WebRTC.
- [ ] Prueba de carga con 4–10 emisores.

> Prototipo inicial para LAN de confianza. Antes de exponerlo fuera de una red privada, implementar autenticación, autorización y HTTPS.
