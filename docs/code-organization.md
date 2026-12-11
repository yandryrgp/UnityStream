# Organización del código y convenciones

El objetivo de esta guía es que cada responsabilidad tenga una ubicación reconocible y que los cambios puedan realizarse sin mezclar interfaz, transporte, estado de sesión y lógica de Unity.

## Estructura de alto nivel

```text
UnityStream/
├── UnityStream.Server/
│   ├── Models/                 # Modelos HTTP y dispositivos
│   ├── Services/               # Registro y broker de señalización
│   └── wwwroot/                # Aplicación web estática
│       ├── index.html          # Dashboard
│       ├── profile/            # Monitor técnico
│       └── viewer/             # Reproductor y editor remoto
│           ├── css/            # Hojas de estilo
│           └── js/             # Lógica del visor
├── UnityStream.Client/
│   ├── Runtime/                # Código compatible con runtime Unity
│   └── Editor/                 # Herramientas exclusivas del Editor
├── UnityStream.Desktop/        # Aplicación WPF
├── UnityStream.WinForms/       # Aplicación Windows Forms
├── UnityStream.Shared/         # Tipos compartidos .NET
├── Examples/                   # Integraciones de ejemplo
├── docs/                       # Documentación del repositorio
└── .editorconfig               # Reglas de formato
```

## Responsabilidades por proyecto

### UnityStream.Server

- `Program.cs`: composición de dependencias, configuración del host y definición de rutas HTTP/WebSocket.
- `Models/`: contratos y modelos de registro/consulta.
- `Services/DeviceRegistry.cs`: inventario de emisores y actividad.
- `Services/SignalingBroker.cs`: conexiones publisher/viewer, enrutamiento y validación de señalización.
- `wwwroot/`: dashboard, perfil técnico y visor. El servidor sirve los recursos web y coordina la señalización; no debe convertirse en un relay de vídeo.

### UnityStream.Client

- `Runtime/UnityStreamClient.cs`: ciclo de vida del emisor, cámaras, peers WebRTC y señalización.
- `Runtime/UnityStreamRemoteSceneEditor.cs`: catálogo de prefabs y operaciones de edición remota de escena.
- `Runtime/UnityStreamConfiguration.cs`: configuración local del emisor.
- `Runtime/UnityStreamCaptureCamera.cs`: identificación de cámaras dedicadas de captura.
- `Editor/`: Inspector, ventana de administración y creación de prefabs.

No introducir referencias a `UnityEditor` dentro de Runtime. Mantener las cámaras de captura separadas de la cámara de juego.

### Clientes de escritorio

- `UnityStream.Desktop`: cliente WPF principal.
- `UnityStream.WinForms`: cliente Windows Forms alternativo.
- `UnityStream.Shared`: tipos .NET compartidos cuando una estructura sea realmente común a los proyectos .NET.

Evitar duplicar contratos entre aplicaciones. Antes de mover un tipo a Shared, comprobar referencias, serialización y compatibilidad.

### Frontend web

- Cada página conserva su punto de entrada independiente.
- El HTML define estructura y controles.
- El CSS contiene presentación y adaptación a pantalla.
- El JavaScript gestiona estado e interacción.
- Los recursos compartidos solo deben extraerse cuando exista una responsabilidad común real y se hayan revisado las rutas relativas.

El visor mantiene sus estilos en `wwwroot/viewer/css/` y su lógica principal en `wwwroot/viewer/js/`. El Dashboard y Perfil todavía contienen recursos embebidos; su extracción a archivos dedicados debe realizarse de forma incremental, preservando IDs, selectores y rutas.

## Convenciones de formato

El repositorio incluye `.editorconfig` como fuente común de formato. En general:

- UTF-8, finales de línea LF y archivo terminado en nueva línea.
- C#: cuatro espacios, llaves en nueva línea y convenciones .NET.
- HTML/XML/JSON/CSS/JavaScript: dos espacios.
- Markdown: conservar legibilidad, títulos jerárquicos y bloques de código con lenguaje indicado.
- Evitar líneas excesivamente largas cuando dificulten revisión; no minificar código fuente.
- No reformatear archivos generados, paquetes compilados ni contenido de terceros.

## Documentación del código

1. Usar XML Documentation (`<summary>`, `<param>`, `<returns>`, `<remarks>`) en tipos y miembros públicos del paquete Unity y bibliotecas compartidas.
2. Comentar decisiones, invariantes, límites y efectos secundarios; no repetir en español lo que ya expresa literalmente una instrucción.
3. En JavaScript, documentar funciones que coordinan ciclos de vida, recursos multimedia, almacenamiento o mensajes de red.
4. Mantener nombres explícitos y consistentes: PascalCase en tipos C#, camelCase en variables y funciones JavaScript.
5. Documentar los campos y tipos de mensajes del protocolo cuando se agreguen o cambien.

## Reglas para refactorizar con seguridad

- No cambiar rutas HTTP, IDs del DOM, nombres de mensajes ni campos JSON como parte de un simple reordenamiento.
- No cambiar el protocolo de señalización en un solo extremo: revisar cliente Unity, broker y visor.
- No detener ni reemplazar el stream principal para realizar tareas secundarias como grabación o vistas auxiliares.
- Liberar explícitamente peers, tracks, cámaras temporales, timers, sockets y URLs de objetos al cerrar o desconectar.
- Mantener separados los cambios de formato, refactorización y nuevas funciones cuando sea posible.
- Compilar los proyectos .NET afectados y ejecutar una prueba real de transmisión después de cambios estructurales.

## Refactorización progresiva recomendada

Los archivos `UnityStreamClient.cs`, `UnityStreamRemoteSceneEditor.cs`, `SignalingBroker.cs` y `viewer-app.js` concentran varias responsabilidades. No deben dividirse en una única operación masiva. Extraer una responsabilidad por cambio, mantener interfaces y protocolo estables, y validar el flujo afectado antes de continuar.
