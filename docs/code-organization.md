# Organización del código

Este documento describe dónde vive cada responsabilidad y qué convenciones seguir al mantener Streaming Unity. El objetivo es que una modificación pueda localizarse sin mezclar interfaz, transporte, estado de sesión y lógica de Unity.

## Estructura principal

```text
UnityStream.Server/
├── Program.cs                         # Arranque, configuración y rutas HTTP/WebSocket
├── Models/                             # Modelos de registro y dispositivos
├── Services/
│   ├── DeviceRegistry.cs               # Registro y heartbeat de emisores
│   └── SignalingBroker.cs              # Sesiones WebSocket, señalización y telemetría
└── wwwroot/
    ├── index.html                      # Dashboard
    ├── profile/                        # Monitor de métricas y eventos
    └── viewer/
        ├── index.html                  # Estructura HTML del visor
        ├── css/
        │   ├── viewer-shell.css         # Estructura compartida de navegación
        │   ├── viewer-app.css           # Estilos propios de transmisión y editor
        │   └── mobile-experience.css    # Ajustes de interacción móvil/táctil
        └── js/
            └── viewer-app.js            # Estado, WebRTC, grabación y editor remoto

UnityStream.Client/
├── Runtime/
│   ├── UnityStreamClient.cs            # Emisor, cámaras, peers WebRTC y señalización
│   ├── UnityStreamRemoteSceneEditor.cs # Protocolo y operaciones del editor remoto
│   ├── UnityStreamConfiguration.cs     # Lectura y escritura de config.ini
│   └── UnityStreamCaptureCamera.cs     # Identificación de cámaras de captura
└── Editor/
    ├── UnityStreamClientEditor.cs      # Inspector personalizado
    ├── UnityStreamManagerWindow.cs     # Ventana de administración
    └── UnityStreamCameraPrefabFactory.cs # Creación de prefabs de cámara
```

## Responsabilidad de cada capa

### Servidor

- `Program.cs`: composición de dependencias y definición de endpoints. La lógica de sesión no debe implementarse aquí.
- `DeviceRegistry`: estado y operaciones del inventario de emisores.
- `SignalingBroker`: conexión de publishers/viewers, validación de dirección de mensajes, reenvío de señalización, permisos temporales del editor y telemetría.
- `wwwroot`: contenido web estático servido por ASP.NET Core.

### Cliente Unity

- `UnityStreamClient`: ciclo de vida del emisor, catálogo de cámaras, conexiones peer y negociación WebRTC.
- `UnityStreamRemoteSceneEditor`: cámaras auxiliares, catálogo de prefabs, recepción de comandos y transformaciones de objetos.
- `UnityStreamConfiguration`: persistencia local de URL y nombre del cliente.
- `Editor/`: únicamente herramientas del Editor de Unity; no introducir dependencias de UnityEditor en Runtime.

### Visor web

- HTML contiene estructura y controles, no bloques extensos de CSS o JavaScript.
- CSS se divide entre estructura compartida, estilos específicos del visor y experiencia táctil.
- JavaScript concentra la sesión de visualización. Los bloques están separados mediante comentarios por responsabilidad: estado, almacenamiento/grabación, cámaras auxiliares, editor remoto, geometría, WebRTC, métricas y señalización.

## Convenciones de mantenimiento

1. Mantener nombres explícitos y consistentes: `PascalCase` para tipos y miembros públicos C#, `camelCase` para variables y funciones JavaScript.
2. Añadir comentarios para explicar intención, invariantes, decisiones técnicas y efectos secundarios; evitar comentarios que repitan literalmente el código.
3. Documentar con XML (`<summary>`, `<param>` y `<returns>`) los contratos públicos de C# que sean parte de la API del paquete.
4. Mantener los mensajes del protocolo WebSocket/DataChannel compatibles entre Unity, servidor y visor. Si cambia un tipo de mensaje o un campo, revisar ambos extremos y actualizar la documentación.
5. No mezclar la captura multimedia con la señalización: el servidor coordina sesiones, mientras el vídeo viaja por WebRTC.
6. No detener ni reemplazar el stream principal para realizar tareas secundarias como grabación o vistas auxiliares.
7. Liberar explícitamente peers, tracks, cámaras temporales, timers, sockets, URLs de objetos y recursos gráficos al cerrar o desconectar.
8. Mantener el código de Unity Editor dentro de `UnityStream.Client/Editor`; Runtime debe seguir compilando en el paquete instalado.
9. Antes de extraer una clase o módulo, identificar sus dependencias y probar la compilación de .NET/Unity y el flujo afectado.
10. No cambiar el comportamiento funcional durante una tarea de organización. Las mejoras funcionales deben ir en cambios separados y verificables.

## Siguiente etapa recomendada

Los módulos `UnityStreamClient.cs`, `UnityStreamRemoteSceneEditor.cs`, `SignalingBroker.cs` y `viewer-app.js` todavía concentran varias responsabilidades internas. Ya cuentan con bloques comentados para facilitar su lectura. Su división en clases/archivos más pequeños debe hacerse de forma incremental, una responsabilidad por cambio, con pruebas de compilación y una sesión real de transmisión después de cada extracción.
