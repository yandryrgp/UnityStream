# UnityStream

Sistema LAN para supervisar aplicaciones Unity 6 y preparar la visualización de sus cámaras en una consola WPF.

## Estructura

```text
UnityStream/
├── UnityStream.Server/    # ASP.NET Core .NET 8: API de dispositivos
├── UnityStream.Desktop/   # Consola de supervisión WPF .NET 8
├── UnityStream.Shared/    # Contratos compartidos
└── UnityStream.Client/    # Paquete UPM para proyectos Unity 6
```

## Funcionalidad implementada

- API para registrar emisores, recibir heartbeats, listar y eliminar dispositivos.
- Registro en memoria con acceso sincronizado y snapshots.
- Dashboard WPF conectado a `GET /api/devices/`, con actualización automática cada 5 segundos.
- Paquete Unity que registra el dispositivo y mantiene su presencia mediante heartbeat.

## Ejecutar el servidor

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Perfil HTTP de desarrollo: `http://localhost:5080`; Swagger: `http://localhost:5080/swagger`.

## Ejecutar la consola

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

Introduce la URL del servidor y pulsa **Conectar**.

## Instalar el cliente en Unity 6

1. Abre **Window > Package Management > Package Manager**.
2. Pulsa **+ > Add package from disk**.
3. Selecciona `UnityStream.Client/package.json` en este repositorio.
4. Añade el componente **UnityStreamClient** a un GameObject de la escena.
5. Configura la URL del servidor. En otro equipo de la LAN usa la IP del PC servidor, por ejemplo `http://192.168.1.20:5080`, no `localhost`.

El cliente actual solo registra el emisor y envía heartbeats. Todavía no captura ni transmite vídeo.

## Próximas fases

- [ ] Verificar compilación y conexión en Visual Studio/Unity.
- [ ] Configuración de cámara/RenderTexture de captura.
- [ ] Señalización WebRTC.
- [ ] Reproducción del flujo en WPF mediante WebView2.
- [ ] Pruebas LAN con 4–10 emisores.

## Seguridad

Esta versión no incorpora autenticación y mantiene los dispositivos solo en memoria. Utilizar únicamente en una LAN privada de confianza hasta implementar autenticación, autorización y HTTPS.
