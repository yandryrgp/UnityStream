# MiniMapa — diseño técnico inicial

**Rama:** `MiniMapa`  
**Base:** `v3.0-stable`  
**Estado:** diseño aprobado; implementación pendiente.  
**Objetivo:** añadir un minimapa persistente al visor web sin alterar el mapa de planta ni el editor remoto existentes.

## 1. Requisitos funcionales

- Mostrar el minimapa en la esquina inferior derecha del área de transmisión.
- Mantenerlo visible durante la transmisión normal y en pantalla completa.
- Ocultarlo mientras el modo Editor esté activo y restaurarlo al salir.
- No mostrarlo en el Dashboard ni en el perfil técnico.
- Reutilizar el sistema de coordenadas y la información de escena de Unity; no duplicar ni incrustar la vista de planta como vídeo.
- Permitir configurar desde Unity orientación, seguimiento, zoom, tamaño y visibilidad.
- Admitir sprites asignados por el desarrollador y un conjunto de iconos predefinidos.
- Representar waypoints, objetos registrados y la posición/dirección de referencia.
- Mantener intactas las versiones estables y desarrollar únicamente en esta rama.

## 2. Decisiones de arquitectura

### Unity (fuente de verdad)

Añadir componentes independientes dentro de `UnityStream.Client/Runtime/`:

- `UnityStreamMiniMap`: configuración global, límites del mapa, referencia de seguimiento y publicación del estado.
- `UnityStreamMiniMapElement`: componente opcional para registrar un objeto de escena y su sprite.
- `UnityStreamMiniMapWaypoint`: componente para definir waypoints con nombre, posición, categoría y sprite.
- `UnityStreamMiniMapSpriteLibrary`: catálogo de sprites predefinidos y personalizados, con identificadores estables.

La configuración global debe incluir, como mínimo:

- Modo de orientación: norte fijo o rotación según la referencia.
- Seguimiento: referencia móvil o centro fijo.
- Referencia seguida: Transform asignado en el Inspector.
- Zoom/escala y límites X/Z del área representada.
- Tamaño del minimapa y visibilidad por categoría.
- Frecuencia de actualización de posiciones.

Los elementos se registrarán y retirarán automáticamente al habilitarse/deshabilitarse o destruirse. La posición se obtiene del mundo Unity usando X/Z; la altura Y no altera la posición 2D del marcador.

### Transporte

Usar un canal de datos dedicado para MiniMapa, separado del canal de edición de escena. El contrato tendrá mensajes versionados para:

- configuración e inicialización del minimapa;
- catálogo de iconos;
- alta/baja de elementos;
- actualización agrupada de posiciones y orientación;
- cambios de visibilidad/estado.

Las posiciones se enviarán agrupadas y a una frecuencia configurable para evitar un mensaje por objeto en cada frame. Los datos del minimapa no deben modificar el protocolo de comandos del editor ni interrumpir el vídeo principal.

### Visor web

Añadir un componente visual independiente dentro de `UnityStream.Server/wwwroot/viewer/`:

- `minimap.js`: recepción y representación de datos.
- `minimap.css`: apariencia, posición y adaptación responsive.
- Un contenedor propio en `viewer/index.html`.

El renderizado será 2D (Canvas o SVG), con los sprites como marcadores. El minimapa tendrá su propio ciclo de actualización y limpieza. No debe depender de la pista de vídeo de la vista de planta.

## 3. Coordenadas y presentación

- Los límites del área se definirán explícitamente desde Unity mediante un rectángulo X/Z o límites equivalentes.
- La conversión de mundo a minimapa normalizará X/Z respecto a esos límites.
- En modo norte fijo, el mapa conserva su orientación y el indicador de referencia rota.
- En modo rotatorio, el indicador de referencia permanece orientado hacia arriba y los marcadores rotan alrededor del centro.
- En seguimiento, el centro representa la referencia configurada; en modo fijo, representa el centro del área.
- El zoom cambia la escala visible sin alterar las posiciones reales de los objetos.
- Los marcadores fuera del área visible se recortan; no se debe inventar una posición para elementos fuera de los límites.

## 4. Catálogo de sprites

Cada categoría podrá seleccionar un sprite personalizado desde el Inspector de Unity. Si no se asigna uno, se utilizará el icono predefinido correspondiente.

Identificadores iniciales propuestos:

- `player`: referencia seguida.
- `waypoint`: waypoint genérico.
- `object`: objeto 3D.
- `target`: objetivo.
- `poi`: punto de interés.
- `destination`: destino.

Los recursos personalizados se serializarán y transmitirán una sola vez por sesión, con caché por identificador/hash. Las actualizaciones normales enviarán únicamente identificadores de sprite y transformaciones. La implementación debe validar tamaño/formato de imagen y manejar sprites no disponibles con el icono predefinido.

## 5. Visibilidad e integración con el Editor

El visor será responsable de mostrar/ocultar el contenedor según el estado real del modo Editor:

- transmisión normal: visible;
- pantalla completa: visible;
- Editor abierto: oculto;
- Editor cerrado: visible de nuevo.

La visibilidad no debe depender de que la vista de planta esté activa. El minimapa no se debe mostrar encima del espacio de trabajo del Editor.

**Restricción de mantenimiento:** no modificar `UnityStreamRemoteSceneEditor.cs` para implementar MiniMapa. La integración debe realizarse mediante componentes nuevos y puntos de extensión independientes del editor.

## 6. Rendimiento y ciclo de vida

- Actualizar posiciones a una frecuencia configurable, inicialmente 5–10 Hz.
- Enviar solo cambios cuando sea posible y agruparlos por lote.
- Cachear sprites por sesión; no codificar imágenes en cada actualización.
- Liberar canales, texturas, listeners, temporizadores y referencias al desconectar.
- Si el canal MiniMapa no está disponible, la transmisión principal y el Editor deben seguir funcionando.
- Si no existe configuración o límites válidos, mostrar el minimapa en estado no disponible en vez de ubicar marcadores incorrectamente.

## 7. Plan de implementación

1. Auditar los puntos de extensión de `UnityStreamClient` y el ciclo de vida de los canales de datos sin alterar el editor.
2. Implementar los modelos, configuración y componentes Runtime de Unity.
3. Implementar el canal dedicado y el contrato versionado.
4. Implementar el overlay web, el catálogo de sprites y la visibilidad vinculada al Editor.
5. Añadir documentación de uso en Unity y ejemplos de configuración.
6. Validar compilación, conexión, múltiples elementos, orientación, seguimiento, zoom, pantalla completa y ocultación/restauración del Editor.

## 8. Criterios de aceptación

- El minimapa aparece abajo a la derecha durante el streaming.
- Sigue visible al entrar en pantalla completa.
- Desaparece al entrar al Editor y vuelve al salir.
- Los waypoints y objetos muestran el sprite configurado o el predefinido.
- Los modos norte fijo/rotatorio y seguimiento/fijo funcionan de forma independiente.
- Zoom, límites y tamaño son configurables desde Unity.
- No se modifica `UnityStreamRemoteSceneEditor.cs`.
- La desconexión y reconexión no dejan marcadores, listeners ni recursos residuales.
- Las funciones de transmisión, grabación, mapa y comandos existentes continúan operativas.


## 9. Estado de implementación — primera integración

La rama `MiniMapa` incorpora una primera versión del sistema:

- Componentes Runtime para registrar objetos y waypoints.
- Catálogo de sprites personalizados con categorías de iconos de reserva.
- Configuración de orientación norte fijo/rotación, seguimiento/fijo, límites X/Z, zoom, dimensiones y frecuencia.
- Canal WebRTC `unitystream-minimap`, independiente del canal `unitystream-scene-control` y disponible para espectadores sin permiso de Editor.
- Overlay 2D en la esquina inferior derecha del visor.
- Ocultación mediante el estado `viewer-editor-active`; el minimapa no depende de la pista de cámara cenital.

Esta integración es una base de desarrollo y todavía requiere compilación en Unity 6, pruebas WebRTC reales, revisión del envío incremental de sprites y validación visual responsive. No se declara lista para producción ni se ha integrado en una versión estable.


## 10. Configuración inicial en Unity

1. Añadir `UnityStreamMiniMap` a un GameObject de la escena (por ejemplo, `UnityStream Systems`).
2. Asignar el componente `UnityStreamClient` en el campo **Stream Client**. Si ambos están activos en la escena, el componente intenta localizarlo automáticamente.
3. Asignar el Transform de la cámara/jugador en **Reference**.
4. Definir **World Min** y **World Max** como límites X/Z de la zona que se desea mostrar.
5. Elegir orientación y seguimiento. Para que el mapa rote con el jugador y lo mantenga centrado, usar `FollowReference` en ambos.
6. Añadir `UnityStreamMiniMapWaypoint` a cada waypoint y `UnityStreamMiniMapElement` a cada objeto que se deba representar.
7. Asignar un Sprite en cada componente o crear una biblioteca desde **Assets → Create → UnityStream → MiniMapa → Sprite Library** y asignarla al manager. Los identificadores de biblioteca para categorías base son `player`, `waypoint`, `object`, `target`, `poi` y `destination`.
8. Si una textura no se puede leer al transmitirla, habilitar **Read/Write** en sus import settings o utilizar una textura legible.

### Alcance de esta primera entrega

Los elementos y waypoints ya se registran y se envían; la interfaz web muestra símbolos de reserva cuando una categoría no tiene un sprite cargado. Los sprites personalizados se transmiten como PNG desde Unity. La selección visual avanzada de sprites predefinidos, los límites/tamaño adaptativos por dispositivo y la validación de mensajes grandes quedan sujetos a las pruebas de integración.

### Pruebas necesarias

- Compilar el paquete en Unity 6 y verificar referencias de Unity WebRTC.
- Confirmar que el canal `unitystream-minimap` abre en espectadores administradores y normales.
- Verificar la carga de sprites con texturas legibles, atlas y sprites individuales.
- Mover la referencia y objetos durante la transmisión y comparar coordenadas.
- Probar norte fijo, mapa rotatorio, seguimiento y centro fijo.
- Confirmar que el minimapa permanece visible en transmisión, pantalla completa y vista de mapa, y que se oculta exclusivamente durante el Editor.
- Verificar reconexión, múltiples espectadores y desconexión sin recursos residuales.


## 11. Corrección de terreno, detección automática y sprites

La primera versión no enviaba un mapa del terreno y no descubría automáticamente objetos sin componente de registro. Esta corrección añade:

- Textura topográfica ligera generada a partir de la altura y las normales de cada componente `Terrain` activo.
- Límites y centro automáticos a partir del terreno cuando `Use Terrain Bounds` está activado.
- Descubrimiento periódico de objetos con `Renderer`; los objetos renderizados que no estén registrados reciben automáticamente `UnityStreamMiniMapElement`.
- Sprites integrados generados por Unity: `player`, `waypoint`, `object`, `target`, `poi`, `destination`, `vehicle`, `building`, `enemy`, `ally`, `camera` y `spawn`.
- Los sprites integrados no requieren importar PNG, atlas ni habilitar Read/Write. Los sprites personalizados siguen teniendo prioridad.

**Alcance visual:** el terreno se representa mediante un relieve topográfico simplificado, no mediante una copia exacta de sus materiales, caminos o vegetación. Los objetos con Renderer aparecen como marcadores, no como modelos 3D completos.


## 12. Selección de iconos en el Inspector

En cada objeto con `UnityStreamMiniMapElement`, el campo **Predefined Icon** permite elegir un icono integrado desde un desplegable. Opciones: Object, Player, Waypoint, Target, Poi, Destination, Vehicle, Building, Enemy, Ally, Camera y Spawn. El campo **Minimap Sprite** puede sobrescribir el icono con un Sprite propio. Si no se asigna, Unity genera y utiliza el icono predefinido automáticamente.

Para waypoints, `UnityStreamMiniMapWaypoint` usa el icono Waypoint de forma predeterminada y permite sobrescribirlo mediante **Minimap Sprite**.


## 13. Configuración después de actualizar la rama

1. Actualizar el repositorio local desde la rama `MiniMapa` y esperar a que Unity termine de importar los scripts.
2. En la escena que se transmite, mantener activo el GameObject que contiene `UnityStreamMiniMap`.
3. En el Inspector, dejar **Auto Discover Scene Renderers** y **Use Terrain Bounds** activados.
4. La escena debe contener un componente Unity `Terrain` activo para generar el fondo topográfico. Si la referencia no está asignada, el centro se calcula desde el terreno; si se asigna, el minimapa sigue ese Transform.
5. Ejecutar la escena y recargar el visor con `Ctrl+F5` para evitar JavaScript/CSS almacenados en caché.

Los objetos con `MeshRenderer`, `SkinnedMeshRenderer` u otro `Renderer` activo se detectan automáticamente. Los objetos que no tengan Renderer (por ejemplo, objetos con solo Collider o datos lógicos) deben llevar `UnityStreamMiniMapElement` o `UnityStreamMiniMapWaypoint` manualmente. Si la escena usa un terreno construido como malla en vez del componente `Terrain`, se detectará como objeto renderizado, pero no se generará el mapa topográfico de altura.
