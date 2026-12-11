# UnityStream — Arquitectura técnica

**Producto:** UnityStream  
**Versión del código inspeccionado:** 0.12.0  
**Rama de trabajo:** `feature/remote-scene-placement`  
**Versión declarada:** `0.12.0`

> Esta guía describe la arquitectura de la rama de trabajo. Las diferencias entre ramas pueden cambiar; no se asume que el contenido coincida con `master` o con una versión etiquetada.

## 1. Alcance

Se documentan los componentes y recursos siguientes:

- `UnityStream.Server`
- `UnityStream.Client`
- `UnityStream.Desktop` (WPF)
- `UnityStream.WinForms`
- `UnityStream.Shared`
- Ejemplos de integración
- Centro de monitoreo web.
- Visor WebRTC.
- Perfil de transmisión.
- Editor remoto de escena.
- Documentación y configuración asociadas.

También se describen los clientes WPF y Windows Forms, la biblioteca compartida y los ejemplos de integración.

## 2. Resumen de arquitectura

UnityStream utiliza una arquitectura cliente-servidor para el registro y la señalización, pero el transporte de vídeo se establece directamente entre Unity y cada espectador mediante WebRTC.

~~~mermaid
flowchart LR
    U["Unity 6<br/>UnityStream.Client"] -->|"HTTP: registro y heartbeat"| S["UnityStream.Server<br/>ASP.NET Core .NET 8"]
    U <-->|"WebSocket: SDP / ICE / control"| S
    U -->|"WebRTC: vídeo directo"| V["Visor web"]
    S -->|"HTTP: páginas y API"| V
    W["UnityStream.WinForms"] -->|"HTTP: inventario"| S
    W -->|"WebView2"| V
~~~

### 2.1 Responsabilidades

| Componente | Responsabilidad |
|---|---|
| UnityStream.Client | Registrar el emisor, capturar cámaras, negociar peers WebRTC y procesar control remoto. |
| UnityStream.Server | Exponer API HTTP, mantener el registro en memoria y enrutar señalización WebSocket. |
| Dashboard web | Consultar emisores y organizar múltiples visores. |
| Visor web | Recibir vídeo, seleccionar cámara/calidad y exponer herramientas de supervisión. |
| Perfil de transmisión | Mostrar métricas, sesiones y eventos recibidos por el servidor. |
| UnityStream.WinForms | Administrar dispositivos y abrir uno o varios visores WebView2. |

El servidor no recibe, decodifica, almacena ni retransmite el flujo multimedia.

## 3. Tecnologías verificadas

| Tecnología | Uso observado |
|---|---|
| Unity 6 / Unity 6000.0 | Entorno objetivo declarado por el paquete. |
| .NET 8 | Servidor y clientes de escritorio Windows. |
| ASP.NET Core Minimal API | Endpoints HTTP del servidor. |
| WebSocket nativo | Señalización JSON bidireccional. |
| WebRTC | Transporte de audio/vídeo y canal de datos. |
| Unity WebRTC 3.0.0 | Implementación WebRTC del emisor Unity. |
| HTML, CSS y JavaScript | Dashboard, visor y perfil web. |
| WebView2 | Renderizado del visor en las aplicaciones de escritorio. |
| IndexedDB | Almacenamiento local de grabaciones del navegador. |

El paquete UPM `com.yandryrgp.unitystream-client` declara la versión 0.12.0, Unity 6000.0 y la dependencia `com.unity.webrtc 3.0.0`. El README del repositorio advierte que Unity WebRTC 3.0.0 está deprecated; su compatibilidad debe validarse antes de una distribución de producción.

## 4. Servidor

### 4.1 Registro de dispositivos

El servicio `DeviceRegistry` mantiene un diccionario protegido por bloqueo. Los datos no se guardan en una base de datos.

Modelo principal:

- `Id`: GUID del dispositivo.
- `Name`: nombre visible.
- `ApplicationVersion`: versión de la aplicación emisora.
- `IpAddress`: dirección observada por el servidor.
- `Status`: Online u Offline.
- `RegisteredAt`: fecha de registro inicial.
- `LastSeenUtc`: última actividad recibida.

El servidor considera Offline un dispositivo cuando han transcurrido más de 15 segundos desde su último heartbeat. El registro permanece en memoria aunque el dispositivo pase a Offline. Reiniciar el proceso elimina el inventario existente hasta que los emisores vuelvan a registrarse.

### 4.2 Endpoints HTTP

| Método | Ruta | Función |
|---|---|---|
| GET | `/` | Estado y versión del servidor. |
| POST | `/api/devices/register` | Registrar o actualizar un emisor. |
| POST | `/api/devices/{id}/heartbeat` | Actualizar actividad e IP. |
| GET | `/api/devices` | Listar dispositivos registrados. |
| DELETE | `/api/devices/{id}` | Eliminar un registro. |
| GET | `/api/profile/metrics` | Obtener inventario, sesiones, métricas e historial de eventos. |
| GET | `/profile` | Redirigir al perfil de transmisión. |
| GET | `/transmission/{deviceId}` | Validar el dispositivo y redirigir al visor. |

El servidor habilita Swagger únicamente en Development.

El protocolo de comandos remotos permite que un visor solicite acciones predefinidas al emisor Unity mediante la señalización existente. Consulta [Sistema de comandos remotos](remote-commands.md). La autenticación queda fuera del alcance de esta versión.

### 4.3 Señalización WebSocket

Endpoint:

~~~text
/ws/signaling?role=publisher|viewer&deviceId=<GUID>
~~~

El dispositivo debe estar registrado antes de abrir el WebSocket. Los roles válidos son:

- `publisher`: emisor Unity.
- `viewer`: espectador.

El servidor admite un publisher por GUID de dispositivo y varias sesiones viewer asociadas a ese dispositivo. El límite efectivo de espectadores lo controla el publisher Unity mediante `maxViewers`, configurable entre 1 y 32 y con valor inicial 10.

El broker valida el destino, el dispositivo asociado y la dirección permitida del mensaje. Los mensajes son JSON de texto y el tamaño máximo aceptado es 64 KiB.

### 4.4 Eventos y telemetría

El broker registra eventos de conexión, desconexión y algunos cambios de cámara/calidad. Mantiene en memoria hasta 1.000 eventos y hasta 5.000 muestras de métricas.

El visor reporta datos WebRTC como RTT, pérdida, bitrate, FPS, jitter, resolución, paquetes y frames descartados. El servidor expone estas muestras mediante `GET /api/profile/metrics`.

La telemetría es volátil: se pierde al reiniciar el servidor.

## 5. Emisor Unity

### 5.1 Paquete

- Nombre UPM: `com.yandryrgp.unitystream-client`
- Versión: 0.12.0
- Motor declarado: Unity 6000.0
- Dependencia: `com.unity.webrtc 3.0.0`

El componente runtime principal es `UnityStreamClient`. La publicación está integrada en este componente; no se requiere un publisher separado.

### 5.2 Identidad y configuración

El Device ID se genera como GUID y se conserva en PlayerPrefs con una clave cuyo ámbito se deriva de un hash SHA-256 de la ruta del proyecto Unity. El nombre predeterminado combina el nombre del equipo y la carpeta del proyecto, con el nombre de producto como alternativa.

La configuración de conexión utiliza:

- `serverUrl`
- `clientName`

El archivo de configuración es `Resources/Config/config.ini` dentro de la estructura de configuración del proyecto Unity. El código de carga/guardado resuelve la ruta física bajo `Application.dataPath/Resources/Config/config.ini`.

### 5.3 Ciclo de conexión

1. Cargar configuración.
2. Obtener o generar Device ID.
3. Registrar el dispositivo mediante HTTP.
4. Iniciar heartbeat periódico.
5. Abrir WebSocket como publisher.
6. Esperar espectadores.
7. Crear una sesión WebRTC por espectador.
8. Recuperar conexiones cuando se detecten fallos, si la reconexión automática está habilitada.

El heartbeat del cliente tiene un valor inicial de 5 segundos y puede configurarse entre 3 y 10 segundos. El servidor marca Offline después de 15 segundos sin actividad. El WebSocket del servidor configura un keep-alive de 25 segundos; este valor no sustituye al heartbeat de la API.

### 5.4 Cámaras dedicadas

Cada cámara de transmisión debe tener:

- Un componente `Camera`.
- El marcador `UnityStreamCaptureCamera`.
- Un GameObject activo en la jerarquía.
- Ausencia del tag `MainCamera`.
- Ausencia de `AudioListener`.

La cámara de juego no se utiliza como fuente de captura. Las cámaras dedicadas permanecen deshabilitadas cuando no están siendo utilizadas. El cliente crea una pista con `CaptureStreamTrack`, guarda el target de render anterior y lo restaura al liberar la captura.

Una misma captura puede compartirse entre varios espectadores que utilizan la misma cámara. Cada espectador mantiene su propia sesión y su propio sender.

### 5.5 Cámaras auxiliares

El emisor admite fuentes auxiliares registradas por el editor remoto:

- Vista de planta: cámara ortográfica secundaria.
- Vista de perspectiva: cámara de previsualización del objeto seleccionado.

La vista de planta se negocia como pista adicional y comienza pausada. La vista de perspectiva se reserva mediante un transceiver de vídeo para el espectador autorizado a editar. Ambas fuentes son independientes de la cámara principal.

### 5.6 Calidad y adaptación

Perfiles disponibles:

| Perfil | Límite inicial de bitrate por espectador |
|---|---:|
| Performance | 1.5 Mbps |
| Balanced | 2.5 Mbps |
| Quality | 4 Mbps |

Son límites configurados, no tasas garantizadas. El emisor combina un factor de adaptación local basado en el tiempo de frame de Unity y un factor de red individual por espectador basado en RTT y pérdida. La resolución no cambia automáticamente durante la sesión.

### 5.7 Estados públicos

El componente expone los estados:

- Stopped
- Connecting
- Connected
- Reconnecting
- Error

También publica eventos de cambio de estado, conexión/desconexión de espectadores y diagnóstico.

## 6. Editor remoto de escena

El editor utiliza un WebRTC DataChannel llamado `unitystream-scene-control`, creado para el espectador al que el servidor asigna permiso de edición.

El servidor concede el control al primer espectador conectado para ese emisor. Si ese espectador se desconecta, promueve al siguiente espectador conectado.

El componente `UnityStreamRemoteSceneEditor` administra:

- Catálogo explícito de prefabs permitidos.
- Miniaturas asignadas o generadas en runtime.
- Colocación, selección, movimiento, traslación, rotación y eliminación de instancias.
- Vista de planta, zoom, desplazamiento y seguimiento.
- Proyección de límites del objeto y controles flotantes.
- Selección independiente por viewer.

Las instancias se crean en runtime. No se modifica ni se guarda el archivo de escena de Unity.

La documentación de uso está en [remote-scene-editor.md](remote-scene-editor.md).

## 7. Visor web

El visor está servido desde:

~~~text
/viewer/?deviceId=<GUID>
~~~

Funciones presentes en la interfaz:

- Recepción WebRTC.
- Selector de cámara y calidad.
- Estadísticas de FPS, bitrate, resolución, pérdida y RTT.
- Ajuste de imagen y pantalla completa.
- Mensajes de espera, desconexión y cámara no disponible.
- Grabación y reproducción local.
- Vista de planta y editor remoto cuando el servidor concede permiso.

La interfaz utiliza CSS responsive y estilos diferenciados para PC, tablet y móvil.

### 7.1 Grabaciones

La grabación se ejecuta en el navegador mediante MediaRecorder. El visor clona las pistas recibidas para grabar sin sustituir ni detener las pistas que mantienen el directo.

La implementación solicita un tipo MIME MP4 y no guarda un archivo WebM renombrado como MP4. Si el navegador no soporta los tipos MP4 comprobados, la grabación se rechaza.

Los archivos se guardan en IndexedDB del navegador, con nombre basado en cliente, cámara y fecha. El usuario puede reproducirlos, descargarlos o eliminarlos desde el panel de grabaciones. No se envían al servidor.


## 8. Dashboard y perfil

### Dashboard

Ruta: `/`

Consulta el inventario de dispositivos y permite mostrar distribuciones de 1, 2, 4, 6, 9 y 16 visores. El dashboard consulta el endpoint de dispositivos periódicamente y crea un iframe por emisor visible.

### Perfil de transmisión

Ruta: `/profile/`

Presenta indicadores globales, gráficos de estabilidad, emisores, cámaras, sesiones WebRTC y registro de eventos. La información procede de la API de métricas y es temporal, ya que se conserva en memoria en el proceso servidor.

## 9. Cliente Windows Forms

`UnityStream.WinForms` es una aplicación Windows Forms independiente con destino `net8.0-windows` y WebView2.

Incluye:

- Formulario principal para consultar dispositivos.
- Conexión HTTP al servidor y actualización periódica.
- Selección múltiple de emisores.
- Visor individual con reconexión y pantalla completa.
- Ventana multistream con un WebView2 por dispositivo seleccionado.

Este componente utiliza el mismo visor web servido por UnityStream.Server; no implementa un segundo pipeline de vídeo.

Consulta [winforms-client-guide.md](winforms-client-guide.md).

## 10. Seguridad y límites conocidos

La versión inspeccionada no implementa autenticación ni autorización de identidad para la API o el WebSocket. El GUID de dispositivo no es una credencial de seguridad.

La configuración inicial está orientada a una LAN privada:

- HTTP para API.
- WebSocket para señalización.
- UDP dinámico negociado por ICE para vídeo.
- Lista ICE inicialmente vacía; no hay STUN/TURN preconfigurado.

No se debe exponer el servidor directamente a Internet o a redes no confiables. Antes de producción se requiere autenticación, autorización, HTTPS/WSS, límites de solicitudes/conexiones y una estrategia ICE apropiada.

## 11. Validación pendiente

La presencia de una función en el código no demuestra que esté validada en todas las plataformas. El README de la rama indica como pendientes las pruebas reales de Unity Editor 6000.0, build Windows y pruebas simultáneas de varios emisores/espectadores.

La capacidad configurable de hasta 32 espectadores no representa una garantía de rendimiento. Deben medirse CPU, GPU, FPS, bitrate, pérdida, RTT y consumo de red en el hardware objetivo.


## 12. Aplicaciones de escritorio y contratos compartidos

`UnityStream.Desktop` contiene la aplicación WPF principal y sus ventanas de visualización individual y multistream. `UnityStream.WinForms` ofrece una alternativa Windows Forms con capacidades equivalentes de consulta y visualización. Ambos proyectos usan WebView2 para alojar el visor web y comparten los contratos .NET que correspondan mediante `UnityStream.Shared`. Los ejemplos de `Examples/` muestran integraciones mínimas y no deben confundirse con las aplicaciones principales.

Para conocer las rutas exactas de las páginas web, consulta [Páginas web alojadas](web-pages.md). La estructura completa y las convenciones de mantenimiento están en [Organización del código](code-organization.md).
