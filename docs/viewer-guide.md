# UnityStream — Manual del dashboard y visor web

**Versión de referencia:** 0.12.0  
**Componente:** contenido web servido por UnityStream.Server

## 1. Acceso

Con el servidor ejecutándose, las rutas principales son:

| Ruta | Descripción |
|---|---|
| `/` | Centro de monitoreo. |
| `/viewer/?deviceId=<GUID>` | Visor de un emisor. |
| `/transmission/<GUID>` | Valida el emisor y redirige al visor. |
| `/profile/` | Perfil de transmisión y telemetría. |

Sustituye la dirección del servidor por la IP LAN correspondiente cuando accedas desde otro dispositivo.

## 2. Centro de monitoreo

El dashboard consulta `GET /api/devices` y presenta el inventario de emisores registrados.

Distribuciones disponibles:

- 1 pantalla.
- 2 pantallas.
- 4 pantallas.
- 6 pantallas.
- 9 pantallas.
- 16 pantallas.

La distribución de una pantalla incorpora navegación entre emisores conectados. En las demás distribuciones, el dashboard crea un iframe por cada emisor visible.

Cuando el operador enfoca un emisor en una cuadrícula múltiple, el dashboard comunica el estado de foco a los visores. La pausa se limita a la sesión de ese espectador: no detiene la transmisión que reciben otros espectadores.

El dashboard incluye un control de pantalla completa. El navegador puede exigir una interacción explícita del usuario para conceder ese permiso.

## 3. Visor de transmisión

El visor establece una sesión WebSocket de señalización y una conexión WebRTC con el emisor indicado por `deviceId`.

### 3.1 Controles principales

| Control | Función |
|---|---|
| Calidad | Solicitar Performance, Balanced o Quality. |
| Cámara | Cambiar entre las cámaras anunciadas por Unity. |
| Grabación | Iniciar o detener la captura local del vídeo principal. |
| Grabaciones | Abrir el historial local de grabaciones. |
| Estadísticas | Mostrar u ocultar métricas de recepción. |
| Ajustar imagen | Controlar el ajuste visual del vídeo. |
| Pantalla completa | Ampliar o restaurar el visor. |

El visor muestra el nombre del cliente en la cabecera y estados de conexión, espera, error y pérdida de cámara. Si el navegador bloquea autoplay, aparece el botón **REPRODUCIR VÍDEO**.

### 3.2 Estadísticas

El panel puede mostrar:

- FPS recibidos.
- Bitrate.
- Resolución.
- Pérdida de paquetes.
- RTT.

El perfil de transmisión del servidor añade jitter, paquetes, frames descartados y estados WebRTC/ICE cuando recibe esas muestras del navegador.

## 4. Grabación y reproducción local

La grabación usa MediaRecorder en el navegador. Para no interrumpir el directo, el código clona las pistas activas del MediaStream principal y entrega las copias al grabador.

### 4.1 Formato

El visor solicita explícitamente tipos MIME MP4 con H.264 y, cuando corresponde, AAC. Solo inicia la grabación si el navegador declara soporte para alguno de los tipos comprobados.

No se cambia la extensión de un WebM para presentarlo como MP4. Si el navegador no soporta MP4, se muestra un error y no se guarda una grabación con extensión incorrecta.

### 4.2 Almacenamiento

Las grabaciones se guardan en IndexedDB, dentro del navegador y del perfil de origen que las creó. No se almacenan en UnityStream.Server ni se comparten automáticamente con otros dispositivos.

El nombre se construye con el cliente, la cámara y la fecha/hora. El historial permite:

- Reproducir.
- Descargar.
- Eliminar mediante un diálogo de confirmación.

El almacenamiento del navegador puede estar sujeto a cuotas y políticas de limpieza del dispositivo. Descarga las grabaciones importantes para conservar una copia independiente.

### 4.3 Independencia del directo

Iniciar o detener la grabación no debe detener la reproducción en vivo ni solicitar una reconexión WebRTC. El grabador utiliza pistas clonadas y las libera al finalizar.

La grabación actual captura las pistas multimedia del vídeo principal, sin incorporar la interfaz del editor.


## 5. Editor de escena y vistas auxiliares

Cuando el servidor concede permiso de edición, el visor habilita el editor remoto y las vistas auxiliares negociadas por WebRTC.

- La vista de planta muestra una cámara ortográfica.
- La vista cercana muestra una perspectiva del objeto seleccionado.
- El panel de planta puede moverse, redimensionarse y expandirse.
- El zoom y desplazamiento de la vista de planta pueden modificar la cámara real de Unity.
- En pantallas táctiles hay controles de movimiento y rotación.

El detalle de configuración, permisos, comandos y limitaciones está en [remote-scene-editor.md](remote-scene-editor.md).

## 6. Diseño adaptativo

El visor incluye una hoja de estilos principal y una hoja de estilos de experiencia móvil.

La interfaz contempla:

- PC: navegación lateral y controles sobre el reproductor.
- Tablet: navegación y paneles ajustados al área útil.
- Móvil: navegación inferior, controles agrupados y paneles compactos.
- Orientación horizontal y vertical.
- Áreas seguras del dispositivo mediante variables CSS.
- Controles táctiles para transformar objetos y gestos de zoom/desplazamiento en la vista de planta.

La orientación horizontal es una disposición recomendada para aprovechar el área de vídeo, pero el CSS también contempla orientación vertical.

## 7. PWA y funcionamiento sin conexión

El servidor publica un manifiesto web en `/manifest.webmanifest` y el dashboard lo referencia. El árbol de la rama auditada no contiene un service worker.

Por tanto, existe configuración de manifiesto y diseño adaptable, pero no debe afirmarse que la aplicación ofrece caché offline o funcionamiento completo sin conexión. La disponibilidad de instalación depende también del navegador y del contexto seguro utilizado.

## 8. Requisitos y limitaciones

- Navegador con soporte WebRTC.
- Acceso HTTP/WebSocket al servidor y conectividad UDP/ICE entre emisor y espectador.
- Interacción del usuario cuando el navegador bloquea autoplay o pantalla completa.
- Soporte MediaRecorder MP4 para grabar en ese navegador.
- El servidor actual no autentica a los espectadores.
- Las grabaciones se almacenan localmente en el navegador.

Para uso en una red no confiable, no publiques el servicio actual sin implementar autenticación, autorización y HTTPS/WSS.
