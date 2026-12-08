# UnityStream Client for Unity 6
## Manual oficial de integración, configuración y desarrollo

**Producto:** UnityStream  
**Componente:** UnityStream.Client  
**Paquete UPM:** `com.yandryrgp.unitystream-client`  
**Versión del paquete:** 0.11.0  
**Motor objetivo declarado:** Unity 6000.0  
**Dependencia WebRTC:** `com.unity.webrtc 3.0.0`

---

## 1. Introducción

UnityStream Client es el componente emisor que se integra en un proyecto Unity. Registra el proyecto ante UnityStream Server, mantiene su presencia, publica un catálogo de cámaras y establece sesiones WebRTC independientes para cada espectador.

El paquete contiene un componente runtime principal:

```csharp
UnityStream.Client.UnityStreamClient
```

La funcionalidad de publicación está integrada en `UnityStreamClient`. No se necesita agregar un segundo componente `UnityStreamPublisher`.

### 1.1 Funciones principales

- Registro HTTP y heartbeat periódico.
- Conexión WebSocket como publisher.
- Negociación WebRTC por espectador.
- Pausa y reanudación de vídeo por espectador al enfocar un cliente en el dashboard; los demás consumidores mantienen sus propias sesiones independientes.
- La pausa sustituye la pista RTP del emisor por `null` y libera la referencia de captura de cámara de ese espectador, conservando la conexión WebRTC para reanudar sin renegociar.
- Catálogo de cámaras seleccionables.
- Selección independiente de cámara y calidad por visor.
- Reutilización de capturas para espectadores que consumen la misma cámara/configuración.
- Liberación de capturas cuando ya no tienen espectadores.
- Reconexión automática con backoff configurable.
- Recuperación individual de sesiones ICE con reintentos.
- Adaptación de bitrate/FPS por carga del bucle Unity y calidad de red reportada por cada visor.
- Diagnóstico desde Inspector y API pública.

---

## 1.2 Pausa individual al enfocar un cliente

Cuando un espectador amplía un cliente desde el dashboard, ese navegador envía `pause_stream` para pausar únicamente los demás clientes visibles en su propia sesión. El emisor ejecuta `ReplaceTrack(null)` en el peer de ese espectador y libera su referencia a la captura de cámara. La conexión WebRTC y la señalización permanecen abiertas para permitir una reanudación rápida.

Al restaurar la vista múltiple, el navegador envía `resume_stream` a los clientes pausados. El emisor vuelve a adquirir la cámara seleccionada y reemplaza la pista RTP. Cada espectador tiene su propio estado: pausar una vista nunca detiene la transmisión que reciben otros espectadores.

La pausa se aplica al enfocar una tarjeta en un diseño múltiple. En el diseño de una sola pantalla, solo se crea el visor del cliente seleccionado; al regresar a un diseño múltiple se vuelven a crear los visores correspondientes.

## 2. Requisitos y compatibilidad

- Unity Editor 6000.0.
- Proyecto de destino Windows para el primer escenario validado.
- Paquete Unity WebRTC `com.unity.webrtc 3.0.0`.
- Acceso HTTP y WebSocket al servidor UnityStream dentro de la LAN.
- Una o más cámaras dedicadas con el componente `UnityStreamCaptureCamera`. La cámara de juego nunca debe registrarse como cámara de captura.

### Aviso sobre la dependencia

El paquete Unity WebRTC 3.0.0 utilizado por esta implementación está marcado como deprecated por Unity. El manifest declara Unity 6000.0, pero eso no sustituye la validación real de compatibilidad en Editor y build Windows. Evalúa una dependencia mantenida antes de convertir el sistema en un producto de producción.

---

## 3. Instalación UPM

1. Clona o descarga el repositorio UnityStream.
2. Abre el proyecto Unity.
3. Abre **Window → Package Management → Package Manager**.
4. Pulsa **+ → Add package from disk...**.
5. Selecciona `UnityStream.Client/package.json`.
6. Espera a que Unity resuelva la dependencia `com.unity.webrtc`.
7. Confirma que el paquete **UnityStream Client** aparece instalado.

El paquete declara:

```json
{
  "name": "com.yandryrgp.unitystream-client",
  "version": "0.11.0",
  "displayName": "UnityStream Client",
  "unity": "6000.0",
  "dependencies": {
    "com.unity.webrtc": "3.0.0"
  }
}
```

Si Unity no puede descargar WebRTC, revisa conectividad HTTPS, proxy y firewall hacia el servicio de paquetes de Unity.

---

## 4. Configuración inicial de la escena

### 4.1 Crear el emisor

1. Abre la escena que contiene la cámara o cámaras que quieras transmitir.
2. Crea un GameObject vacío llamado `UnityStream`.
3. Añade el componente **UnityStreamClient**.
4. Configura **Server Base Url** con la dirección del servidor, por ejemplo `http://192.168.1.20:5080`.
5. Abre **Tools → UnityStream → Panel de control → Cámaras** y genera los prefabs de captura, o crea cámaras independientes y añade `UnityStreamCaptureCamera`.
6. Coloca las cámaras de captura en las posiciones de la escena desde las que quieres transmitir. No uses la cámara del jugador ni la cámara etiquetada `MainCamera`.
7. Registra únicamente las cámaras dedicadas y selecciona **Default Camera**.
8. Mantén inicialmente resolución 1280 × 720 y perfil Performance.
9. Inicia UnityStream Server y entra en Play Mode.

**No agregues UnityStreamPublisher.** Si una escena antigua conserva ese componente o aparece como **Missing (Mono Script)**, elimina la referencia antigua y deja un solo `UnityStreamClient`.

### 4.2 Registrar cámaras desde el Inspector

El Inspector personalizado y el panel de control registran únicamente cámaras con el componente `UnityStreamCaptureCamera`. Los botones **Agregar selección** y **Detectar escena** omiten cámaras normales, cámaras `MainCamera` y cámaras que tengan `AudioListener`.

No agregues la cámara del jugador a `Available Cameras`. Añade el componente `UnityStreamCaptureCamera` solo a cámaras creadas para transmisión. El componente marca esa cámara como exclusiva de captura y la mantiene deshabilitada mientras no haya espectadores. Durante la captura, UnityStream la habilita y utiliza su `targetTexture`; al liberar la última sesión, restaura el target anterior y vuelve a deshabilitarla.

Después de registrar las cámaras, revisa **Available Cameras**, **Camera Configurations** y **Default Camera**. La cámara predeterminada debe ser una cámara dedicada válida y estar activa en la jerarquía.

**Detección y reintento automático (0.11.0):** el cliente ya no se deshabilita si al iniciar no existe una cámara de captura activa. Permanece conectado al servidor y vuelve a buscar cámaras `UnityStreamCaptureCamera` cada segundo (intervalo configurable en **Camera Retry Interval Seconds**). También detecta cámaras marcadas aunque sus GameObjects comiencen inactivos. Cuando una cámara se activa, la selecciona y permite iniciar la transmisión. Si una cámara que estaba transmitiendo se desactiva, el emisor retira temporalmente esa pista y reintenta hasta encontrar una cámara válida. Las cámaras normales, `MainCamera` y cámaras con `AudioListener` siguen excluidas.


### 4.5 Aviso de transmisión detenida por pérdida de cámara

Si la cámara que está transmitiendo se desactiva o deja de estar disponible, el emisor notifica a cada visor afectado. El reproductor oculta el último fotograma para no mostrar una imagen congelada y presenta el mensaje **“La transmisión de vídeo se detuvo porque la cámara dejó de estar activa. Esperando recuperación…”**. Cuando el cliente detecta una cámara válida y vuelve a adjuntar la pista WebRTC, el aviso desaparece y el vídeo continúa. Esta notificación se aplica individualmente a cada espectador.

### 4.3 Device ID y nombre

El cliente mantiene un identificador GUID persistente en PlayerPrefs con un ámbito derivado del proyecto Unity. Así se distingue un proyecto de otro en la misma máquina. Si **Device Name Override** está vacío, el nombre predeterminado combina el nombre del equipo Windows y el nombre de la carpeta del proyecto Unity (con el nombre del producto como alternativa).

No copies manualmente el mismo Device ID entre proyectos distintos: cada emisor debe tener una identidad propia.

---

## 4.4 Prefabs y panel de control del Editor

El paquete incluye herramientas de Editor para crear plantillas de cámara y administrar el emisor sin agregar componentes runtime adicionales.

Abre **Tools → UnityStream → Panel de control** para acceder al panel con tres secciones:

- **Resumen:** URL del servidor, nombre del emisor, máximo de espectadores, perfil de calidad y rendimiento adaptativo.
- **Cámaras:** cámara predeterminada, lista de cámaras, detección de cámaras de escena, registro de la selección y generación de prefabs.
- **Herramientas:** reconexión, prueba HTTP del servidor, copia del Device ID y selección del objeto emisor.

El Inspector de `UnityStreamClient` también ofrece botones para agregar cámaras seleccionadas, detectar cámaras de escena, abrir el panel y generar las plantillas.

### Generar prefabs

Pulsa **Crear prefabs estándar**. Unity crea la carpeta `Assets/UnityStream/Prefabs` y guarda:

| Prefab | Uso |
|---|---|
| `UnityStream_CaptureCamera.prefab` | Cámara exclusiva de captura; no usa el tag MainCamera |
| `UnityStream_SecondaryCaptureCamera.prefab` | Segunda cámara exclusiva de captura |
| `UnityStream_FourCameraCaptureRig.prefab` | Rig de cuatro cámaras exclusivas orientadas en cuatro direcciones |

Los prefabs incorporan `UnityStreamCaptureCamera`. Sus cámaras están deshabilitadas en reposo y no participan en el renderizado de la vista del jugador. Al comenzar una captura, el cliente habilita solo la cámara dedicada requerida; al terminar, restaura su target de render y la deshabilita. Ajusta sus posiciones, rotaciones, clipping planes y parámetros ópticos a la escena real. El rig de cuatro cámaras es una disposición inicial de ejemplo, no un sistema automático de seguimiento.

Después de arrastrar los prefabs a la escena, selecciona sus cámaras y pulsa **Agregar selección** o **Detectar escena**. Comprueba que aparecen en **Cámaras disponibles** y selecciona la cámara predeterminada. Mantén la cámara de juego separada: no le añadas `UnityStreamCaptureCamera` ni la registres en UnityStream.

**Migración desde 0.6.0:** sustituye las antiguas referencias a cámaras de juego por los nuevos prefabs de captura. La cámara `MainCamera` ya no se registra automáticamente; el cliente requiere al menos una cámara con `UnityStreamCaptureCamera`.

## 5. Configuración del componente

Los valores se ajustan desde el Inspector del componente.

### 5.1 Conexión

| Campo | Valor inicial / función |
|---|---|
| Server Base Url | `http://localhost:5080`; sustituir por IP LAN para equipos remotos |
| Device Name Override | Nombre visible personalizado; opcional |
| Heartbeat Interval Seconds | 5 segundos por defecto; normalizado entre 3 y 10 |
| Automatic Reconnection | Activa la reconexión automática |
| Reconnect Initial Delay Seconds | 2 segundos por defecto |
| Reconnect Maximum Delay Seconds | 30 segundos por defecto |

El cliente registra el dispositivo mediante HTTP, abre WebSocket y mantiene heartbeat. Si se pierde la conexión, la espera de reconexión aumenta progresivamente hasta el máximo configurado.

### 5.2 Cámaras

| Campo | Función |
|---|---|
| Available Cameras | Cámaras ofrecidas a los visores |
| Default Camera | Cámara inicial para nuevos espectadores |
| Camera Configurations | Nombre visible, habilitación, resolución y FPS por cámara |
| Width / Height | Resolución de captura general inicial |
| Max Framerate | Límite de FPS configurado por fuente |

Cada fuente debe ser un GameObject activo en la jerarquía con `Camera` y `UnityStreamCaptureCamera`. El componente `Camera` permanece deshabilitado cuando no transmite; el estado seleccionable se controla mediante `Camera Configurations`. La configuración por cámara permite definir nombre visible, habilitación, ancho, alto y FPS máximo.

### 5.3 Perfil de streaming

| Perfil | Bitrate máximo inicial por espectador |
|---|---:|
| Performance | 1.5 Mbps |
| Balanced | 2.5 Mbps |
| Quality | 4 Mbps |

El límite de FPS se toma de **Max Framerate** en la configuración de la cámara (30 FPS por defecto; rango configurable de 5 a 60). El componente aplica los límites por `RTCRtpSender` individual. Son topes configurados, no tasas constantes ni resultados de rendimiento medidos.

El campo **Max Viewers** admite de 1 a 32 y su valor predeterminado es 10. Si se alcanza el límite, el publisher rechaza nuevas sesiones.

### 5.4 Adaptación

Con **Adaptive Performance** activado, el cliente:
- Observa el tiempo medio de frame del bucle Unity y reduce progresivamente bitrate y FPS cuando detecta carga elevada.
- Recupera gradualmente los límites cuando el tiempo de frame vuelve a valores saludables.
- Evalúa RTT y pérdida de paquetes por espectador mediante muestras de intervalos, no solo contadores acumulados.
- Reduce bitrate con mayor rapidez ante degradación severa y exige varias muestras buenas antes de recuperar calidad (histéresis para evitar oscilaciones).
- Mantiene un límite mínimo de bitrate adaptativo del 35% del perfil elegido; la escala de red se aplica individualmente a cada espectador.
- El visor reintenta automáticamente la conexión WebSocket de señalización con espera exponencial, hasta un máximo de 15 segundos.
- El emisor recupera sesiones ICE fallidas con hasta cuatro intentos y espera progresiva, liberando la sesión anterior antes de crear otra.

La adaptación es heurística y complementaria al control de congestión interno de WebRTC. No reemplaza un SFU ni garantiza un bitrate concreto. La resolución de captura no cambia automáticamente durante una sesión. La reconexión del visor puede volver a negociar el medio si el servidor y el emisor siguen disponibles.

---

## 6. Arquitectura de transmisión

### 6.1 Una conexión por visor

Cada espectador dispone de su propia `RTCPeerConnection`. El servidor asigna un identificador a cada sesión viewer y enruta la señalización al publisher correspondiente.

### 6.2 Captura compartida

La captura de una cámara dedicada se reutiliza entre espectadores que ven esa misma fuente/configuración. Cada peer recibe una referencia a la pista compartida. UnityStream nunca llama a `SetActive`, cambia el tag ni cambia la cámara de juego. Cuando el último espectador deja de utilizar una fuente, libera la pista, restaura el `targetTexture` previo y deshabilita la cámara dedicada.

### 6.3 Cambio de cámara

El visor solicita una cámara mediante señalización. El publisher valida que la cámara dedicada esté registrada y habilitada y actualiza únicamente la pista del sender mediante `RTCRtpSender.ReplaceTrack` cuando está disponible.

La selección no cambia la cámara activa del juego, no modifica `Camera.main` y no activa/desactiva las cámaras de gameplay. Cada visor puede seleccionar una fuente independiente. La cámara de juego y las cámaras de transmisión son objetos distintos.

### 6.4 Calidad por visor

Cada viewer puede seleccionar Performance, Balanced o Quality. La calidad se aplica al sender correspondiente y no altera directamente el perfil elegido por los demás espectadores.

---

## 7. API pública

El componente expone los siguientes eventos y miembros:

### 7.1 Estado y eventos

```csharp
public UnityStreamConnectionState ConnectionState { get; }
public int ConnectedViewerCount { get; }
public int ActiveCameraCount { get; }
public float AverageFrameTimeMs { get; }
public string DeviceId { get; }

public event Action<UnityStreamConnectionState> ConnectionStateChanged;
public event Action<string> ViewerConnected;
public event Action<string> ViewerDisconnected;
public event Action<string> Diagnostic;
```

Estados:
- `Stopped`
- `Connecting`
- `Connected`
- `Reconnecting`
- `Error`

### 7.2 Métodos de control

```csharp
Reconnect()
GetConnectedViewerIds()
RegisterCamera(Camera camera, string displayName = null)
UnregisterCamera(Camera camera)
SetDefaultCamera(Camera camera)
SetCameraEnabled(Camera camera, bool enabled)
SetViewerCamera(string viewerId, Camera camera)
SetViewerQuality(string viewerId, string quality)
GetDiagnosticsSummary()
TestServerConnection(callback)
```

Los métodos de cámara y de selección devuelven `bool` cuando corresponde para indicar si la operación solicitada se pudo aplicar. Valida el resultado antes de asumir que la cámara o el perfil han cambiado.

### 7.3 Ejemplo de eventos

```csharp
using UnityEngine;
using UnityStream.Client;

public sealed class StreamMonitor : MonoBehaviour
{
    [SerializeField] private UnityStreamClient streamClient;

    private void OnEnable()
    {
        if (streamClient == null) return;

        streamClient.ConnectionStateChanged += OnConnectionStateChanged;
        streamClient.ViewerConnected += OnViewerConnected;
        streamClient.ViewerDisconnected += OnViewerDisconnected;
        streamClient.Diagnostic += OnDiagnostic;
    }

    private void OnDisable()
    {
        if (streamClient == null) return;

        streamClient.ConnectionStateChanged -= OnConnectionStateChanged;
        streamClient.ViewerConnected -= OnViewerConnected;
        streamClient.ViewerDisconnected -= OnViewerDisconnected;
        streamClient.Diagnostic -= OnDiagnostic;
    }

    private void OnConnectionStateChanged(UnityStreamConnectionState state)
    {
        Debug.Log($"UnityStream state: {state}");
    }

    private void OnViewerConnected(string viewerId)
    {
        Debug.Log($"Viewer connected: {viewerId}");
    }

    private void OnViewerDisconnected(string viewerId)
    {
        Debug.Log($"Viewer disconnected: {viewerId}");
    }

    private void OnDiagnostic(string detail)
    {
        Debug.Log($"UnityStream: {detail}");
    }
}
```

Asigna el componente UnityStreamClient al campo `streamClient` desde el Inspector.

---

## 8. Diagnóstico desde el Inspector

Durante Play Mode, el Inspector personalizado muestra:
- Estado de conexión.
- Número de espectadores conectados.
- Número de capturas activas.
- Resumen de diagnóstico por espectador.
- Cámara y perfil de calidad de cada peer.
- Métricas de rendimiento disponibles.

Acciones:
- **Reconectar:** solicita una reconexión manual.
- **Copiar ID del dispositivo:** copia el GUID del emisor.
- **Probar conexión con el servidor:** realiza una prueba HTTP del endpoint de dispositivos.

Fuera de Play Mode puedes configurar cámaras y parámetros, pero los controles de diagnóstico de conexión se habilitan durante la ejecución.

---

## 9. Reproductor y supervisión

El cliente no incluye una aplicación de escritorio dentro del paquete UPM. La visualización se realiza desde:
- El centro de monitoreo web servido por UnityStream.Server.
- UnityStream.Desktop (WPF).
- UnityStream.WinForms.

Para visualizar:
1. Ejecuta el servidor.
2. Ejecuta la escena Unity.
3. Comprueba que el dispositivo aparece Online.
4. Abre el dashboard o el cliente de escritorio conectado al mismo servidor.
5. Selecciona el dispositivo y abre su visor.
6. Autoriza reproducción si el navegador bloquea autoplay.

El visor ofrece selector de cámara, perfil de calidad, estadísticas WebRTC y controles de ampliación/restauración.

---

## 10. Red y seguridad

La primera configuración está diseñada para una LAN privada:
- HTTP y WebSocket usan el puerto TCP configurado en el servidor (5080 en el perfil de desarrollo).
- El vídeo usa WebRTC y puertos UDP dinámicos negociados mediante ICE.
- El cliente configura inicialmente una lista de ICE servers vacía.

No hay autenticación de emisor ni visor en esta versión. No expongas el servidor a Internet. Para una implementación de producción se requieren autenticación, emparejamiento, autorización por dispositivo, HTTPS/WSS y una estrategia ICE apropiada para la topología de red.

---

## 11. Pruebas de aceptación recomendadas

Ejecuta estas pruebas en Editor y en una build Windows real:

| Prueba | Resultado esperado |
|---|---|
| Servidor disponible al iniciar Unity | Registro correcto y estado Connected |
| Servidor apagado al iniciar Unity | Reintentos y recuperación al iniciar el servidor |
| Un visor conectado | Peer creado y vídeo visible |
| Dos visores simultáneos | Dos peers independientes |
| Cambio de cámara en un visor | Solo cambia ese visor |
| Perfiles distintos por visor | Cada sender mantiene su propio perfil |
| Desconectar un visor | Se libera su peer; los demás continúan |
| Último visor desconectado | Se libera la captura que ya no está en uso |
| Cámara deshabilitada | No debe poder seleccionarse |
| Límite de espectadores alcanzado | El siguiente visor recibe rechazo |
| Carga elevada de Unity | Se observa reducción adaptativa de bitrate/FPS |
| Pérdida o RTT elevado en un visor | El ajuste de red afecta a ese peer |

### Capacidad

El objetivo de diseño es admitir varios espectadores, con una meta inicial de 4–10. No interpretes el valor Max Viewers como garantía de rendimiento. La carga de codificación, memoria, GPU y ancho de banda de subida depende del equipo y de la configuración. Incrementa el número de espectadores de forma gradual y registra FPS, tiempo de frame, bitrate, RTT y pérdida.

---

## 12. Solución de problemas

| Problema | Posibles causas / acciones |
|---|---|
| No aparece UnityStreamClient | Verifica instalación del paquete UPM y errores de compilación |
| No registra el emisor | Comprueba Server Base Url, IP LAN, firewall y que el servidor esté iniciado |
| Siempre aparece Offline | Revisa heartbeat y conectividad HTTP |
| Cámara no aparece en visor | Agrégala en Available Cameras, habilítala y verifica que esté activa |
| Vídeo negro | Comprueba cámara, escena activa, permisos/estado de WebRTC, ICE y tráfico UDP |
| Solo funciona en localhost | Sustituye localhost por la IP LAN del servidor en los equipos remotos |
| Reconexión no ocurre | Revisa Automatic Reconnection y los mensajes Diagnostic |
| Falla un solo visor | Revisa el diagnóstico de ese viewer, ICE y el límite Max Viewers |
| Baja tasa de cuadros | Reduce resolución, FPS o perfil y vuelve a medir |
| Diferencias entre Editor y build | Valida paquetes, backend gráfico, plataforma y compatibilidad WebRTC en una build Windows |

---

## 13. Versionado y mantenimiento

La versión del paquete UPM se define en `UnityStream.Client/package.json`. La versión actual documentada aquí es 0.5.0.

Al actualizar el paquete:
1. Lee el historial de cambios del repositorio.
2. Haz copia de la escena/proyecto Unity.
3. Actualiza el paquete UPM.
4. Revisa los componentes antiguos y Missing Scripts.
5. Verifica cámaras, cámara predeterminada y Server Base Url.
6. Ejecuta las pruebas de aceptación en Editor y build Windows.

---

## 14. Referencias

- [Repositorio UnityStream](https://github.com/yandryrgp/UnityStream)
- [Manual oficial del servidor](server-guide.md)
- [Configuración detallada del emisor](unity-client-setup.md)
- [Protocolo WebSocket de señalización](signaling-protocol.md)
- [Ejemplo Unity 6](../Examples/Unity/README.md)
- [Unity WebRTC](https://github.com/Unity-Technologies/com.unity.webrtc)

## Configuración de conexión mediante INI

El paquete incluye una plantilla en `UnityStream.Client/Runtime/Resources/Config/config.ini`.
Al iniciar por primera vez, el cliente crea una copia editable en:

`Application.persistentDataPath/Config/config.ini`

Ejemplo:

```ini
[UnityStream]
serverUrl=http://localhost:5080
clientName=Mi proyecto Unity
```

- `serverUrl`: URL base de `UnityStream.Server`, sin barra final obligatoria.
- `clientName`: nombre que aparecerá en los paneles de espectadores. Si queda vacío, se usa el nombre automático del dispositivo/proyecto.
- Los valores se leen automáticamente al iniciar el componente `UnityStreamClient`.
- Para guardar cambios realizados desde código, llama a `SaveConfiguration()` después de modificar la configuración del componente, o usa `UpdateConnectionConfiguration(url, nombre)` para actualizar y guardar ambos valores.
- En una compilación, `Resources` es contenido empaquetado y no es escribible. Por eso la copia persistente es el archivo que debe editarse en el equipo donde se ejecuta la aplicación.
