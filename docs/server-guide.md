# UnityStream Server
## Manual oficial de instalación, operación y administración

**Producto:** UnityStream  
**Componente:** UnityStream.Server  
**Plataforma:** ASP.NET Core sobre .NET 8  
**Arquitectura:** servidor de registro y señalización para transmisión WebRTC en red local  
**Estado del documento:** documentación técnica de la implementación actual

---

## 1. Propósito y alcance

UnityStream Server coordina emisores Unity y clientes de supervisión dentro de una LAN. Sus responsabilidades son:

- Registrar los proyectos Unity que publican vídeo.
- Mantener la presencia de cada emisor mediante heartbeat.
- Exponer el inventario de dispositivos y su estado.
- Gestionar conexiones WebSocket de señalización.
- Enrutar mensajes de negociación WebRTC (SDP) y candidatos ICE entre el emisor correcto y cada visor.
- Servir el centro de monitoreo y el reproductor web incluidos en `wwwroot`.

**El servidor no recibe ni retransmite el vídeo.** Una vez negociada la conexión, los paquetes multimedia circulan directamente entre el emisor Unity y cada visor mediante WebRTC.

### 1.1 Límites de la versión actual

- Diseñado inicialmente para redes LAN privadas.
- No incluye autenticación, autorización por usuario ni emparejamiento.
- El registro de dispositivos se mantiene en memoria y se pierde al reiniciar el proceso.
- No incluye STUN/TURN preconfigurado.
- La capacidad de espectadores depende de CPU/GPU del emisor y de la red. El objetivo de 4–10 espectadores debe validarse con pruebas reales; no es una garantía de capacidad.

No expongas esta versión directamente a Internet ni a redes no confiables.

---

## 2. Arquitectura

```text
                    RED LAN PRIVADA
┌─────────────────────┐       HTTP + WebSocket       ┌──────────────────────────┐
│ Unity 6              │ ────────────────────────────> │ UnityStream.Server       │
│ UnityStreamClient    │                               │ ASP.NET Core / .NET 8    │
│ Publisher WebRTC     │ <──── SDP / ICE relay ──────> │                          │
└──────────┬──────────┘                               │  DeviceRegistry          │
           │                                          │  SignalingBroker         │
           │          Vídeo WebRTC directo            │  REST API                │
           ├─────────────────────────────────────────>│  Dashboard / Viewer      │
           │                                          └────────────┬─────────────┘
           │                                                       │
           │                  Vídeo WebRTC directo                 │
           └───────────────────────────────────────────────────────┤
                                                                   │
                                                     ┌─────────────▼──────────┐
                                                     │ Navegador / WPF /      │
                                                     │ WinForms con WebView2  │
                                                     └────────────────────────┘
```

### 2.1 Proyectos de la solución

| Proyecto | Responsabilidad |
|---|---|
| `UnityStream.Server` | API REST, WebSocket signaling y contenido web |
| `UnityStream.Client` | Paquete UPM para Unity 6; registro y publicación WebRTC |
| `UnityStream.Desktop` | Aplicación WPF con WebView2 |
| `UnityStream.WinForms` | Cliente Windows Forms |
| `UnityStream.Shared` | Contratos compartidos |

### 2.2 Flujo de conexión

1. Unity envía el registro HTTP del dispositivo.
2. El servidor crea o actualiza su entrada en el registro en memoria.
3. Unity mantiene su presencia enviando heartbeat.
4. Unity abre un WebSocket con rol `publisher`.
5. Cada visor abre un WebSocket con rol `viewer` y el mismo `deviceId`.
6. El servidor enruta SDP offer/answer e ICE entre el publisher y el viewer específico.
7. Unity crea una conexión `RTCPeerConnection` independiente por visor.
8. El vídeo se transmite directamente mediante WebRTC.

El servidor admite un publisher activo por dispositivo y múltiples sesiones viewer asociadas al mismo dispositivo.

---

## 3. Requisitos

- Windows 10/11 o Windows Server compatible con .NET 8.
- .NET 8 SDK para desarrollo, o .NET 8 Runtime para ejecutar una publicación framework-dependent.
- Acceso de red entre servidor, equipos Unity y estaciones de supervisión.
- Firewall configurado para permitir el servicio en el perfil de red privada.

Comprueba la instalación:

```powershell
dotnet --info
```

---

## 4. Obtener y compilar el proyecto

Clona el repositorio:

```powershell
git clone https://github.com/yandryrgp/UnityStream.git
cd UnityStream
```

Restaura y compila:

```powershell
dotnet restore .\UnityStream.slnx
dotnet build .\UnityStream.slnx -c Release
```

Para compilar únicamente el servidor:

```powershell
dotnet build .\UnityStream.Server\UnityStream.Server.csproj -c Release
```

---

## 5. Ejecutar el servidor

### 5.1 Desarrollo local

```powershell
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

El perfil HTTP de desarrollo utiliza normalmente:

- Servicio: `http://localhost:5080`
- Swagger UI: `http://localhost:5080/swagger` (solo cuando el entorno es Development).

La dirección real de escucha depende del perfil de lanzamiento y de la configuración ASP.NET Core.

### 5.2 Escuchar en la red local

Para escuchar en todas las interfaces IPv4:

```powershell
$env:ASPNETCORE_URLS = "http://0.0.0.0:5080"
dotnet run --project .\UnityStream.Server\UnityStream.Server.csproj
```

Desde otro equipo, utiliza la IP LAN del servidor, por ejemplo:

```text
http://192.168.1.20:5080
```

No configures `localhost` en los clientes remotos: localhost siempre apunta al propio equipo cliente.

### 5.3 Publicar para Windows x64

```powershell
dotnet publish .\UnityStream.Server\UnityStream.Server.csproj -c Release -r win-x64 --self-contained false -o .\publish\server
```

Ejecuta la publicación:

```powershell
cd .\publish\server
$env:ASPNETCORE_URLS = "http://0.0.0.0:5080"
dotnet .\UnityStream.Server.dll
```

Esta publicación requiere .NET 8 Runtime instalado. Para una publicación self-contained, utiliza `--self-contained true` y el ejecutable generado.

---

## 6. Firewall y puertos

### 6.1 TCP del servidor

El puerto TCP 5080 es el ejemplo usado por el perfil de desarrollo y las instrucciones del proyecto. Autoriza el puerto solo para redes privadas:

```powershell
New-NetFirewallRule -DisplayName "UnityStream Server TCP 5080" -Direction Inbound -Protocol TCP -LocalPort 5080 -Action Allow -Profile Private
```

Ajusta el puerto si despliegas el servicio en otro endpoint.

### 6.2 Tráfico multimedia WebRTC

El puerto HTTP/WebSocket del servidor **no transporta el vídeo**. WebRTC negocia conectividad entre emisor y visor y utiliza puertos UDP dinámicos. Permite la comunicación UDP necesaria entre los equipos de la LAN y revisa las políticas del firewall si la señalización conecta pero no aparece vídeo.

La versión LAN inicial usa `iceServers: []`; no hay STUN/TURN configurado por defecto. Redes segmentadas, NAT o firewalls restrictivos pueden requerir una solución ICE adicional.

---

## 7. API REST

Base URL de ejemplo: `http://<servidor>:5080`.

### 7.1 Estado del servicio

`GET /`

Devuelve información básica del servicio, estado y marca de tiempo UTC.

### 7.2 Registrar un dispositivo

`POST /api/devices/register`

Content-Type: `application/json`

```json
{
  "deviceId": "7d9a9b9e-6a4e-4e18-b8e2-3d0e53a1b611",
  "deviceName": "Unity - Linea 01",
  "applicationVersion": "1.0.0"
}
```

Validaciones actuales:
- `deviceId` debe ser un GUID distinto de Empty.
- `deviceName` es obligatorio y admite hasta 100 caracteres.
- `applicationVersion` es obligatoria y admite hasta 30 caracteres.

La IP se obtiene de la conexión HTTP; no la envía el cliente en el cuerpo.

### 7.3 Heartbeat

`POST /api/devices/{id}/heartbeat`

Actualiza la última actividad y la IP detectada. Responde `200` si el dispositivo está registrado o `404` si no existe.

El cliente Unity envía heartbeat cada 5 segundos por defecto. El intervalo es configurable en el Inspector.

### 7.4 Listar dispositivos

`GET /api/devices`

Devuelve los dispositivos registrados, ordenados por nombre, con estos campos:

| Campo | Descripción |
|---|---|
| `id` | GUID del dispositivo |
| `name` | Nombre visible |
| `applicationVersion` | Versión de la aplicación Unity |
| `ipAddress` | IP observada por el servidor |
| `status` | `Online` o `Offline` |
| `registeredAt` | Fecha de primer registro |
| `lastSeenUtc` | Último heartbeat |

Un dispositivo se considera Offline cuando han pasado más de 15 segundos desde su último heartbeat. El registro no se elimina automáticamente por estar Offline.

### 7.5 Eliminar un dispositivo

`DELETE /api/devices/{id}`

Elimina la entrada del registro en memoria. Responde `204 No Content` si la elimina o `404 Not Found` si no existe.

**Nota:** la API actual no persiste el inventario en base de datos. El registro se reconstruye cuando los emisores vuelven a registrarse.

---

## 8. WebSocket de señalización

Endpoint:

```text
ws://<servidor>:5080/ws/signaling?role=<publisher|viewer>&deviceId=<GUID>
```

Roles permitidos:
- `publisher`: conexión del componente UnityStreamClient.
- `viewer`: conexión de un navegador o cliente de visualización.

El dispositivo debe estar registrado antes de abrir el WebSocket. El servidor rechaza roles desconocidos, GUID inválidos y dispositivos no registrados.

### 8.1 Mensajes

El servidor envía `hello` con `connectionId`, `deviceId` y `role`. También notifica eventos como `publisher_connected`, `viewer_connected`, `waiting_for_publisher`, `publisher_disconnected` y `viewer_disconnected`.

Los mensajes de señalización admitidos incluyen:

| Dirección | Tipo | Función |
|---|---|---|
| Publisher → Viewer | `offer` | SDP offer |
| Viewer → Publisher | `answer` | SDP answer |
| Ambos sentidos | `ice` | Candidato ICE |
| Publisher → Viewer | `camera_catalog` | Catálogo de cámaras |
| Viewer → Publisher | `select_camera` | Solicitar cámara |
| Publisher → Viewer | `camera_selected` / `camera_error` | Resultado de selección |
| Viewer → Publisher | `set_quality` | Solicitar perfil de calidad |
| Publisher → Viewer | `quality_updated` | Confirmación de perfil |
| Viewer → Publisher | `network_quality` | RTT y pérdida observada |
| Publisher → Viewer | `viewer_rejected` / `viewer_error` | Rechazo o error |

Cada mensaje dirigido incluye `targetId`. El servidor valida que el destino pertenezca al mismo dispositivo y que la dirección del mensaje sea válida. El tamaño máximo de mensaje de señalización es 64 KiB.

La especificación detallada está en [signaling-protocol.md](signaling-protocol.md).

---

## 9. Centro de monitoreo web

Abre:

```text
http://<servidor>:5080/
```

El dashboard:
- Consulta `GET /api/devices` cada 4 segundos.
- Presenta emisores Online y su estado.
- Ofrece distribuciones de 1, 2, 4, 6, 9 y 16 vistas.
- En distribución de una vista, permite navegar entre emisores conectados.
- Inserta el reproductor web en cada tarjeta.
- Permite ampliar/restaurar una vista desde el control del propio visor.
- Ajusta la tarjeta al área disponible cuando hay un único emisor en distribuciones múltiples.
- El reproductor ofrece selector de cámara, perfil de calidad, estadísticas, ajuste de vídeo y ampliación/restauración.

El nombre del emisor se muestra en la parte superior central del reproductor. La dirección IP permanece disponible en los datos del inventario/API, pero no forma parte de ese rótulo visual.

### Reproducción

El navegador puede requerir una interacción del usuario para iniciar audio/vídeo debido a las políticas de autoplay. Si aparece el botón de reproducción, pulsa **Reproducir vídeo**.

---

## 10. Configuración y operación recomendada

1. Asigna una IP estable o reserva DHCP para el equipo servidor.
2. Mantén servidor y emisores dentro de la LAN prevista.
3. Configura la misma base URL en cada UnityStreamClient y en cada aplicación de supervisión.
4. Autoriza TCP del servidor en el firewall privado.
5. Verifica que el emisor aparezca Online antes de abrir un visor.
6. Comprueba vídeo con un visor antes de incorporar más espectadores.
7. Escala gradualmente y mide rendimiento del emisor, no solo del servidor.

El servidor es principalmente un coordinador de señalización; el coste de codificación y subida del vídeo recae en la máquina Unity.

---

## 11. Diagnóstico

| Síntoma | Comprobaciones |
|---|---|
| No abre el dashboard | Comprueba que el proceso escucha en la IP/puerto correctos y que TCP está permitido |
| Swagger no aparece | Swagger está habilitado solo en Development |
| Unity no se registra | Verifica URL, GUID generado, nombre y acceso HTTP al endpoint |
| El dispositivo aparece Offline | Comprueba heartbeat, conectividad y que el proceso Unity siga activo |
| WebSocket devuelve 404 | El dispositivo debe registrarse antes de conectar |
| WebSocket devuelve 400 | Revisa `role`, `deviceId` y que la solicitud sea WebSocket |
| Hay señalización pero no vídeo | Revisa conectividad UDP/ICE, firewall, VLAN y que ambos peers puedan comunicarse |
| Un visor no conecta | Comprueba que el publisher está activo y que no existe ya otro publisher para el mismo dispositivo |
| Vídeo se congela con varios visores | Reduce perfil/resolución y mide CPU, GPU, bitrate y pérdida en la máquina emisora |

### Registros

Revisa la consola donde se ejecuta el servidor y la consola de Unity. En el visor web, consulta las herramientas de desarrollador del navegador para errores de WebSocket, WebRTC y reproducción.

---

## 12. Seguridad y puesta en producción

La implementación actual no autentica las llamadas REST ni las conexiones WebSocket. Un dispositivo registrado y su GUID no constituyen un mecanismo de autorización robusto.

Antes de producción o de exponer el servicio fuera de una LAN privada, implementa:
- Identidad y autenticación de emisores y espectadores.
- Tokens de emparejamiento de corta duración y autorización por dispositivo.
- HTTPS/WSS y gestión segura de certificados.
- Límites de conexiones, sesiones y tasa de solicitudes.
- Persistencia controlada del registro si se requiere inventario entre reinicios.
- Política de firewall de mínimo privilegio.
- STUN/TURN solo cuando la topología de red lo requiera.
- Registro de auditoría y métricas operativas.

No publiques el servicio actual directamente en Internet.

---

## 13. Referencias del repositorio

- [Código del servidor](../UnityStream.Server/)
- [Centro de monitoreo](../UnityStream.Server/wwwroot/index.html)
- [Reproductor web](../UnityStream.Server/wwwroot/viewer/index.html)
- [Protocolo de señalización](signaling-protocol.md)
- [Manual oficial del cliente Unity](unity-client-guide.md)
- [README del proyecto](../README.md)
