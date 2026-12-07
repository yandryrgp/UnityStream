# UnityStream

Sistema LAN para transmitir la imagen renderizada de aplicaciones Unity 6 hacia una consola de supervisión WPF.

## Arquitectura del repositorio

```text
UnityStream/
├── UnityStream.Server/   # ASP.NET Core .NET 8: registro y administración de emisores
├── UnityStream.Desktop/  # Consola de supervisión WPF .NET 8
├── UnityStream.Shared/   # Contratos compartidos
└── README.md
```

## Objetivo funcional

- 4–10 emisores Unity 6 en una red local.
- Solo visualización; no se contempla control remoto.
- Captura de una cámara o RenderTexture dentro de Unity, no del escritorio completo.
- WebRTC para transportar vídeo; el servidor coordinará el establecimiento de sesiones.
- La consola WPF mostrará los emisores y reproducirá sus flujos mediante WebView2.

## Ejecutar el servidor

Desde la raíz del repositorio:

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

El perfil HTTP de desarrollo escucha en `http://localhost:5080`; Swagger se abre en `/swagger`.

## Ejecutar la consola WPF

```powershell
dotnet run --project .\UnityStream.Desktop\UnityStream.Desktop.csproj
```

En la consola, introduce la URL del servidor (por ejemplo, `http://localhost:5080`) y pulsa **Conectar**. El panel consulta la lista de emisores cada cinco segundos.

## Estado del desarrollo

- [x] API inicial de registro, heartbeat, listado y eliminación de emisores.
- [x] Registro en memoria con snapshots thread-safe.
- [x] Dashboard WPF inicial conectado a `GET /api/devices/`.
- [ ] Prueba de compilación integrada y validación LAN.
- [ ] Paquete cliente reutilizable para Unity 6.
- [ ] Señalización WebRTC.
- [ ] Reproducción de vídeo WebRTC en WPF/WebView2.
- [ ] Prueba de carga de 4–10 emisores.

## Seguridad

La API inicial no autentica emisores y el registro se conserva solo en memoria. Mantener el servicio en una LAN privada de confianza. Antes de exponerlo fuera de esa red, añadir autenticación/autorización, HTTPS y validación de los dispositivos permitidos.
