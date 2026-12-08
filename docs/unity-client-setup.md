# Configuración del emisor Unity 6

## Requisitos

- Unity Editor 6000.0.
- Windows x64 para el primer prototipo.
- El equipo Unity y el PC de supervisión deben estar en la misma LAN.
- UnityStream.Server debe estar ejecutándose y accesible por IP.

## Instalar UnityStream.Client

En el proyecto Unity, abre **Window > Package Management > Package Manager** y selecciona **Add package from disk**. Busca el archivo `UnityStream.Client/package.json` de este repositorio.

El paquete declara `com.unity.webrtc 3.0.0` y referencia el assembly `Unity.WebRTC`.

> Aviso: Unity ha marcado su paquete WebRTC como deprecated. La versión 3.0.0 declara Unity 6000.0 en su manifest y se utiliza aquí para un prototipo inicial sobre el Editor actual del proyecto. No tratar esta combinación como una base de producción sin probarla en el Editor y en una build Windows. Unity recomienda evaluar Unity Render Streaming como alternativa; su tabla pública de compatibilidad no enumera Unity 6, así que no se ha sustituido automáticamente.

## Configurar la escena

1. Crea un GameObject vacío llamado `UnityStream`.
2. Añade únicamente el componente **UnityStreamClient** al GameObject.
3. En **Available Cameras**, agrega las cámaras que quieras ofrecer a los espectadores.
5. Selecciona **Default Camera** para elegir la cámara inicial.
6. En **Server Base Url**, introduce la IP LAN del servidor, por ejemplo `http://192.168.1.20:5080`.
7. Mantén inicialmente 1280×720 y el perfil **Performance**.
8. Ejecuta el servidor y luego Play en Unity.
9. Comprueba en la consola que el emisor se conecta y que el dispositivo permanece Online.

El componente único registra el dispositivo, renueva su presencia con un heartbeat cada 5 segundos (configurable en el Inspector), abre WebSocket y publica las cámaras. No agregues el antiguo componente `UnityStreamPublisher`: su funcionalidad ya está integrada en `UnityStreamClient`. Si actualizas una escena que tenía ambos componentes, elimina el componente antiguo que aparezca como **Missing (Mono Script)** y conserva un solo `UnityStreamClient`; después vuelve a asignar las cámaras y la cámara predeterminada en el Inspector.

### Selección individual de cámaras

El visor web incluye un selector **CÁMARA**. Cada espectador puede cambiar su cámara sin afectar a los demás. La captura se comparte entre los espectadores que estén viendo la misma cámara y se libera cuando ya nadie la utiliza. El cambio utiliza `RTCRtpSender.ReplaceTrack` sin crear una nueva negociación SDP cuando el runtime lo admite. El servidor solo retransmite señalización; no recibe los paquetes de vídeo.

### Perfil de transmisión

El perfil se configura en el Inspector, en **Streaming Performance**:

| Perfil | Captura inicial | FPS máximos | Bitrate máximo por espectador |
|---|---:|---:|---:|
| Performance (predeterminado) | 1280×720 | 30 | 1.5 Mbps |
| Balanced | 1280×720 | 30 | 2.5 Mbps |
| Quality | 1280×720 | 30 | 4 Mbps |

El límite de bitrate se aplica individualmente a cada `RTCRtpSender`. Por tanto, el tráfico total de subida puede crecer aproximadamente con el número de espectadores (por ejemplo, 4 espectadores con el perfil Performance pueden requerir hasta unos 6 Mbps, sin contar sobrecarga). El límite es un máximo, no una tasa garantizada. El emisor sincroniza la cadencia de vídeo con el bucle de Unity al conectarse ICE.

Estos valores son límites iniciales de configuración, no resultados de benchmarks. Hay que medirlos con una build real y ajustar según GPU/CPU, códec y red.

## Abrir el vídeo desde WPF

1. Inicia Unity y espera a que aparezca como Online.
2. En la consola WPF, conecta con la misma URL del servidor.
3. Pulsa **Ver vídeo** en la fila del emisor.
4. Abre el mismo dispositivo desde otro cliente para probar espectadores simultáneos.

## Prueba de red y capacidad

La primera prueba utiliza ICE sin servidores STUN/TURN, para conexiones directas dentro de la misma LAN. Si los equipos están en VLAN separadas, detrás de NAT o con firewall restrictivo, habrá que revisar rutas/puertos y valorar STUN/TURN.

Permite el puerto TCP 5080 en el firewall de Windows solo para el perfil de red privada y la subred local. El transporte de medios WebRTC usa puertos UDP dinámicos negociados por ICE; el puerto HTTP del servidor no es el puerto de vídeo.

El objetivo de validación es 4–10 espectadores simultáneos. No se considera una capacidad garantizada hasta medir en una build real: prueba primero 2, luego 4 y finalmente aumenta gradualmente. Registra FPS del emisor, CPU/GPU, memoria, tráfico de red y estabilidad de cada visor. Si el rendimiento cae, reduce resolución o bitrate antes de aumentar espectadores. La implementación aplica límites de bitrate y FPS, adapta bitrate por carga local (tiempo medio de frame) y recibe RTT/pérdida de paquetes desde cada visor para ajustar individualmente el bitrate de ese espectador. Es una adaptación heurística, no un algoritmo congestion-control equivalente a un SFU profesional ni una garantía de calidad.

## Limitaciones

- La implementación multi-viewer está incorporada en el código, pero requiere validación de vídeo real en Unity Editor 6000.0 y build Windows.
- La reconexión automática está implementada con espera progresiva. La recuperación vuelve a registrar el emisor y crea nuevas sesiones; los espectadores deben negociar de nuevo.
- No hay autenticación ni cifrado de medios en esta versión LAN.
- La dependencia Unity WebRTC 3.0.0 está deprecated; evalúa una alternativa mantenida antes de producción.


## Funciones añadidas en UnityStream Client 0.5.0

### Reconexión y estado
- El cliente reintenta el registro HTTP y la conexión WebSocket al detectar fallos.
- El intervalo usa backoff progresivo, configurable entre el retardo inicial y el máximo.
- Al recuperarse, el emisor vuelve a registrarse y los espectadores vuelven a negociar WebRTC.
- Si una sesión ICE individual falla, el emisor intenta recrear ese peer hasta tres veces; si no se recupera, el visor recibe un error claro.
- El Inspector muestra los estados Stopped, Connecting, Connected, Reconnecting y Error.
- Se puede solicitar reconexión desde el Inspector en Play Mode o mediante `UnityStreamClient.Reconnect()`.

### Cámaras configurables
- Cada entrada de **Camera Configurations** permite asignar cámara, nombre visible, habilitar/deshabilitar, resolución y FPS.
- Los espectadores solo reciben cámaras habilitadas y disponibles.
- Las fuentes también pueden registrarse o retirarse en tiempo de ejecución mediante `RegisterCamera`, `UnregisterCamera` y `SetCameraEnabled`; `SetDefaultCamera` cambia la cámara inicial para nuevos espectadores.
- Las capturas de una misma cámara/configuración se reutilizan mientras tengan espectadores.
- Cuando el último espectador deja de usar una cámara, se libera su pista y se restaura el `targetTexture` anterior; el heartbeat de presencia permanece activo.
- Cada espectador puede cambiar de cámara sin cambiar la selección de los demás.
- Las resoluciones distintas de una cámara se configuran por fuente; los espectadores que comparten esa cámara comparten esa captura.

### Calidad y adaptación
- El selector **CALIDAD** del visor permite escoger Performance, Balanced o Quality por espectador.
- El máximo de espectadores se configura en **Max Viewers** (1–32; predeterminado 10). Los excedentes reciben un mensaje de rechazo.
- La adaptación local reduce o recupera gradualmente el bitrate y FPS de todos los emisores según el tiempo medio de frame de Unity.
- La adaptación de red reduce o recupera bitrate y FPS por espectador usando RTT y pérdida reportados por su visor.
- Los perfiles son límites superiores. La resolución de captura se configura por cámara y no cambia automáticamente durante una sesión; esto evita recrear pistas compartidas sin una renegociación controlada. La adaptación no sustituye pruebas de capacidad en la máquina final.

### API pública y diagnóstico
El componente expone eventos `ConnectionStateChanged`, `ViewerConnected`, `ViewerDisconnected` y `Diagnostic`, además de:
- `Reconnect()`
- `GetConnectedViewerIds()`
- `RegisterCamera(camera, displayName)` / `UnregisterCamera(camera)`
- `SetCameraEnabled(camera, enabled)` / `SetDefaultCamera(camera)`
- `SetViewerCamera(viewerId, camera)`
- `SetViewerQuality(viewerId, "Performance" | "Balanced" | "Quality")`
- `GetDiagnosticsSummary()`
- `TestServerConnection(callback)`

El Inspector personalizado muestra estado, espectadores y capturas activas durante Play Mode, permite copiar el Device ID, probar el servidor y solicitar reconexión.

Ejemplo de suscripción a eventos desde otro componente:

```csharp
private void OnEnable()
{
    streamClient.ConnectionStateChanged += OnConnectionStateChanged;
    streamClient.ViewerConnected += OnViewerConnected;
    streamClient.ViewerDisconnected += OnViewerDisconnected;
}

private void OnDisable()
{
    streamClient.ConnectionStateChanged -= OnConnectionStateChanged;
    streamClient.ViewerConnected -= OnViewerConnected;
    streamClient.ViewerDisconnected -= OnViewerDisconnected;
}
```

### Recomendación de validación 0.5.0
1. Probar registro con el servidor apagado y encenderlo después; confirmar que el cliente se recupera sin reiniciar Unity.
2. Conectar varios visores y verificar el límite de espectadores.
3. Cambiar cámara y calidad desde dos visores, comprobando que sus selecciones son independientes.
4. Simular carga alta de CPU y comprobar que bitrate y FPS se reducen y se recuperan gradualmente.
5. Revisar en cada visor RTT/pérdida y verificar que la adaptación solo afecta a ese espectador.
6. Probar cámaras con diferentes resoluciones/FPS en una build Windows, no solo en Editor.
