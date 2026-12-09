# Editor remoto de escena y vista de planta

Esta funcionalidad permite que un espectador autorizado coloque prefabs, seleccione y transforme objetos desde el visor web. Solo ese espectador recibe la cámara cenital ortográfica secundaria; los demás ven únicamente la cámara principal.

## Componentes añadidos

- `UnityStreamClient`: abre un canal WebRTC DataChannel independiente por espectador (`unitystream-scene-control`). Los mensajes recibidos se pasan a la cola de Unity y se procesan desde `Update`.
- `UnityStreamRemoteSceneEditor`: catálogo de prefabs permitidos, cámara cenital runtime y operaciones de colocar/seleccionar/mover.
- `UnityStream.Server/wwwroot/viewer/index.html`: panel Editor escena, vídeo principal y panel adicional de vista de planta. El segundo track WebRTC se enruta a su propio elemento de vídeo.

## Configuración en Unity

1. Actualiza el paquete UnityStream Client con esta rama.
2. En la escena que emite vídeo, crea un GameObject llamado por ejemplo `RemoteSceneEditor`.
3. Añade el componente `UnityStreamRemoteSceneEditor`.
4. Asigna el componente `UnityStreamClient` al campo Stream Client (si no lo asignas, se busca automáticamente).
5. En la sección **Vista de planta**, deja activado `Create Top View Camera`. Configura `Top View Center` para indicar el centro del área que deseas editar, `Top View Height` para la altura de la cámara y `Top View Orthographic Size` para el área visible. `Top View Width` y `Top View Height Pixels` controlan la resolución del segundo flujo.
6. En Allowed Prefabs, agrega cada prefab permitido:
   - `id`: identificador corto único, por ejemplo `crate`.
   - `prefab`: prefab que se podrá instanciar.
7. Configura Placement Layers para incluir el terreno y las superficies sobre las que se permitirá colocar. Esas superficies deben tener Collider.
8. La cámara que usa el espectador debe ser la cámara que renderiza el vídeo. El raycast utiliza la cámara asociada a esa sesión.
9. Ejecuta la escena y abre el visor web. Cuando el DataChannel esté abierto, pulsa **Editor escena**.

## Uso

- **Colocar desde la vista principal**: selecciona un prefab y haz clic en una superficie visible.
- **Colocar desde la vista de planta**: selecciona un prefab y haz clic en la vista cenital. Unity lanza el raycast desde la cámara ortográfica.
- **Seleccionar**: haz clic en un objeto creado por este editor desde cualquiera de las dos vistas.
- **Mover desde planta**: con un objeto seleccionado, cambia a Mover y haz clic en otra posición de la vista cenital para desplazarlo sobre la superficie.

El editor corrige el letterboxing del vídeo y transforma el clic a coordenadas de viewport. Los objetos deben tener Collider para poder seleccionarlos. El terreno debe tener Collider para recibir colocaciones. La selección es independiente por espectador. La cámara de planta se genera automáticamente y no reemplaza ni aparece en el selector de cámara principal. El encuadre y el centro de la vista cenital se configuran desde los campos `Top View Orthographic Size` y `Top View Center` del componente en Unity.

### Controles de la vista de planta en el navegador

- Arrastra la barra superior del panel para colocarlo donde quieras.
- Arrastra la esquina inferior derecha para cambiar su tamaño.
- Pulsa **⛶** para expandir la vista de planta y **⤢** para volver al panel flotante.
- Usa **+**, **−**, el porcentaje o la rueda del ratón para controlar el zoom (100 % a 500 %).
- Activa **✋ Desplazar vista** y arrastra el fondo para recorrer la imagen; desactívalo para volver a colocar o seleccionar objetos.
- Estos ajustes de panel, zoom y desplazamiento son locales a ese navegador y no cambian la cámara principal ni la vista de otros espectadores. El desplazamiento mueve la ventana sobre la imagen recibida; el área de mundo que capta la cámara cenital sigue dependiendo de `Top View Center` y `Top View Orthographic Size` en Unity.

## Acceso de espectadores y control exclusivo

- El servidor asigna el control de escena a un solo espectador por dispositivo/emisor: el primero que se conecta recibe el permiso de edición.
- Ese espectador recibe el canal DataChannel de control y el segundo flujo de vídeo de la cámara cenital.
- Los demás espectadores reciben únicamente la cámara principal. No reciben la vista de planta ni un canal de control, y no pueden abrir el editor.
- Si el espectador que controla se desconecta, el servidor concede el permiso al siguiente espectador conectado. Unity vuelve a negociar su conexión para habilitar el canal de control y la vista de planta.
- La interfaz web oculta las herramientas para los espectadores sin permiso, pero la restricción principal se aplica en la asignación de sesiones del servidor y en la creación del canal/track desde Unity.

## Alcance y seguridad

- Las instancias se crean solo en runtime; no se modifica ni guarda el archivo de escena o el proyecto.
- Solo se pueden instanciar prefabs incluidos explícitamente en Allowed Prefabs.
- Solo se procesan los comandos `editor.list`, `object.place`, `object.select` y `object.move`.
- No se ejecuta código arbitrario ni se aceptan nombres de objetos o rutas de recursos desde el navegador.
- Los cambios de escena afectan al proceso Unity que está transmitiendo. Esta primera etapa no sincroniza ni persiste cambios entre ejecuciones.

## Prueba recomendada

1. Añade un Plane con MeshCollider o BoxCollider y configura su layer en Placement Layers.
2. Agrega un prefab sencillo con Collider (por ejemplo, un cubo) al catálogo.
3. Abre el visor y espera a que indique que el editor está conectado.
4. Pulsa Editor escena, elige el cubo y haz clic en una zona visible del Plane.
5. Cambia a Seleccionar, pulsa el cubo y después cambia a Mover y pulsa otra zona del Plane.
6. Comprueba que la vista de planta aparece al mismo tiempo que el vídeo principal y que puedes colocar un segundo objeto desde la vista cenital.

Si el clic no produce impacto, comprueba que el Collider está habilitado y que su layer está incluido en Placement Layers.


### Zoom y desplazamiento reales de la cámara cenital

Los controles de zoom, rueda y desplazamiento envían comandos por el canal de control exclusivo. Unity modifica directamente el `orthographicSize` y la posición de la cámara cenital creada por `UnityStreamRemoteSceneEditor`. Ya no se aplica `transform: scale/translate` al vídeo del navegador. Por tanto, el encuadre cambia en la cámara real y se refleja en la transmisión de la vista de planta. El arrastre del panel y su redimensionamiento siguen siendo acciones locales de la ventana del visor.


### Teclado y gizmos por vista

Con un objeto seleccionado, el modo **Mover** acepta flechas izquierda/derecha para X, arriba/abajo para Z y RePág/AvPág para Y. En modo **Rotar**, Q/E giran sobre Y, R/F sobre X y T/G sobre Z. Los pasos se configuran en el Inspector de `UnityStreamRemoteSceneEditor` mediante `Keyboard Move Step` y `Keyboard Rotation Step`.

El gizmo y el contorno de selección se muestran en la vista activa: la cámara principal o la vista de planta. Al expandir la vista de planta, el gizmo pasa a esa superficie; al restaurarla, vuelve a la cámara principal. También cambia a la vista sobre la que se hace clic para seleccionar o editar.


### Acciones rápidas sobre el objeto seleccionado

Al seleccionar una instancia creada por el editor, aparecen tres botones pequeños sobre el objeto: Mover, Rotar y Eliminar. Los modos Mover y Rotar se controlan con el teclado indicado en el panel. El menú lateral conserva únicamente Colocar y Seleccionar. El botón Eliminar borra la instancia runtime de la escena y no modifica ni elimina el prefab original del proyecto.


### Miniaturas del catálogo de prefabs

Cada elemento de **Allowed Prefabs** permite asignar opcionalmente un campo **Thumbnail** de tipo Sprite. La textura del Sprite debe tener activado **Read/Write** en sus import settings. Unity envía una miniatura PNG reducida (máximo 128 × 128 y 24 KB) junto con el catálogo; el navegador la muestra en la biblioteca. Si no se asigna Sprite, la biblioteca conserva el icono genérico. Las miniaturas se envían por el canal de control y no forman parte del vídeo.


### Generación automática de miniaturas 3D

El componente genera automáticamente una miniatura para cada prefab permitido que no tenga un Sprite asignado. Utiliza una cámara y una luz temporales, renderiza el modelo en una capa aislada y captura una imagen PNG. No requiere UnityEditor y está diseñado para ejecutarse también en builds.

En el Inspector, la sección **Miniaturas automáticas** permite activar/desactivar esta función, elegir resolución (64–256 px), capa de previsualización (8–31) y color de fondo. La miniatura generada se conserva en caché durante la ejecución. Un Sprite asignado manualmente sigue teniendo prioridad.

La previsualización desactiva los MonoBehaviours, animadores, audio, colliders, cuerpos rígidos, cámaras y luces del clon temporal para evitar que interfieran con el juego. Los prefabs que no tengan componentes Renderer compatibles no producirán miniatura. La captura utiliza Camera.Render y debe comprobarse en el pipeline gráfico y plataforma de destino.


### Indicadores anclados al objeto durante el movimiento de cámara

El emisor actualiza la proyección del objeto seleccionado para cada visor a 15 actualizaciones por segundo (configurable entre 5 y 30). El contorno y los botones flotantes se recalculan usando los límites reales de los Renderer y la cámara activa. Por eso siguen al objeto cuando la cámara principal se mueve, cambia el zoom o se desplaza la vista de planta, aunque el objeto permanezca quieto. Si el objeto sale del encuadre, los indicadores se ocultan sin perder la selección ni bloquear los controles de teclado; vuelven a aparecer al regresar al encuadre.


### Activación manual de herramientas desde el visor web

Las herramientas de edición permanecen ocultas al abrir la transmisión. El usuario autorizado puede mostrar u ocultar el panel de edición con **F7**. La vista de planta permanece oculta aunque su pista de vídeo ya esté conectada y solo aparece/ desaparece al pulsar **F8**. Las teclas se procesan desde el visor web y no requieren modificar la escena ni el componente emisor. Si el visor no tiene permisos de edición o la pista cenital no está disponible, las teclas no habilitan esas funciones.


### Ahorro de recursos de la vista en planta
- La vista en planta permanece detenida al conectar, aunque su panel esté oculto.
- Al pulsar F8 se solicita al emisor Unity activar la captura y el envío de esa cámara.
- Al cerrar la vista con F8, Unity sustituye la pista secundaria por `null`, libera la captura de cámara y deja de codificar/enviar ese vídeo. La pista WebRTC queda preparada para reactivarse sin renegociar la conexión.
- La pausa de la vista en planta es independiente de la transmisión principal.
