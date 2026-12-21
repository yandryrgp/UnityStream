# Vista Mapa compacta (rama MiniMapa)

## Decisión de arquitectura

La rama `MiniMapa` no implementa un mapa adicional. Reutiliza la vista **Mapa** que ya forma parte de Streaming Unity v3.0.

La única representación del mapa en el visor es el panel `topViewPanel`, que contiene `topViewVideo` y recibe la pista de vídeo de la cámara cenital que registra `UnityStreamRemoteSceneEditor`.

## Comportamiento

- Durante la transmisión normal, la vista Mapa se presenta automáticamente en formato compacto en la esquina inferior derecha.
- La vista compacta y la vista Mapa ampliada usan el mismo elemento de vídeo, la misma cámara de Unity y la misma pista WebRTC.
- El botón de ampliar alterna entre el formato compacto y el espacio de mapa ampliado.
- El zoom y el desplazamiento siguen usando los comandos existentes `topView.zoom` y `topView.pan`.
- Al entrar al Editor, se amplía la vista Mapa existente y se oculta el formato compacto. Al salir, se restaura el estado de zoom guardado y vuelve el formato compacto.
- La vista principal de transmisión permanece activa mientras se muestra el mapa compacto. El comportamiento de pausa de vídeo principal de la vista Mapa ampliada se conserva.
- El tamaño del panel compacto se adapta a escritorio, tablet y móvil, y se puede redimensionar mediante el control nativo del panel.

## Representación de símbolos

- El minimapa superpone iconos 2D configurados desde Unity sobre el vídeo de la cámara cenital existente.
- `UnityStreamMapSymbols` permite asignar un `Transform`, un `Sprite`, una etiqueta opcional y el tamaño para cada marcador.
- Los sprites se envían una sola vez por conexión; después sólo se transmiten posiciones normalizadas.
- La cámara cenital utiliza las capas seleccionadas en `mapBackgroundLayers`. Para ocultar los modelos en el minimapa, coloca el terreno/fondo en una capa propia (por ejemplo `Ground`) y selecciona únicamente esa capa. Durante `editor.view` se restaura la máscara completa para que el Editor conserve los objetos 3D.
- La textura de cada Sprite debe tener `Read/Write` habilitado para poder convertirla a PNG.

## Configuración en Unity

1. Añadir `UnityStreamMapSymbols` al mismo GameObject que `UnityStreamRemoteSceneEditor`.
2. En `Map Background Layers`, seleccionar únicamente las capas de terreno/fondo que deban verse detrás de los iconos. No incluir la capa de los modelos 3D.
3. En `Symbols`, crear una entrada por marcador, asignar su `Target` (Transform), `Icon` (Sprite), etiqueta opcional y tamaño.
4. En los import settings de cada textura de icono, activar `Read/Write`.
5. Al entrar en el Editor, los modelos vuelven a mostrarse; al salir, la cámara vuelve a renderizar sólo el fondo y el navegador dibuja los símbolos.

## Componentes reutilizados

- `UnityStreamRemoteSceneEditor`: cámara cenital, seguimiento de la cámara principal, zoom, desplazamiento y estado de mapa.
- `UnityStreamMapSymbols`: catálogo de sprites y posiciones de marcadores configurados en Unity.

### Símbolos predeterminados incluidos

`UnityStreamMapSymbols` genera un conjunto inicial de iconos en memoria, por lo que no necesitas descargar ni importar imágenes para empezar:

| Tipo en el Inspector | Uso sugerido |
|---|---|
| Player | Jugador o cámara principal |
| Waypoint | Punto de ruta |
| Objective | Objetivo o destino |
| Vehicle | Vehículo |
| Building | Edificio o estructura |
| Camera | Cámara |
| Danger | Zona de peligro |
| Spawn | Punto de aparición |
| Custom | Utiliza exclusivamente el Sprite personalizado asignado |

En cada elemento de `Symbols`, selecciona el tipo, asigna el `Target` y deja `Icon` vacío para usar el icono integrado. Si asignas un Sprite, este reemplaza el icono predeterminado. Los iconos integrados se generan como texturas legibles y no requieren activar Read/Write; esa opción sólo aplica a sprites personalizados.
- `UnityStreamClient`: pista auxiliar de cámara cenital ya existente. No se crea un canal de datos independiente para el mapa.
- `viewer-app.js`: ciclo de vida de la pista, alternancia compacto/ampliado y navegación del Editor.
- `viewer-shell.css`: presentación compacta y responsive del mismo panel de mapa.

## Componentes paralelos retirados

Se retiraron de esta rama los componentes creados inicialmente para el mapa independiente:

- `UnityStreamMiniMap.cs`
- `UnityStreamMiniMapElement.cs`
- `UnityStreamMiniMapSpriteLibrary.cs`
- `UnityStreamMiniMapWaypoint.cs`
- `viewer/js/minimap.js`
- `viewer/css/minimap.css`
- El canal WebRTC `unitystream-minimap` y su API de envío de datos.

No se generan terrenos, objetos 3D ni snapshots de mapa separados. Los sprites configurados son únicamente marcadores 2D superpuestos; sus posiciones se proyectan con la cámara cenital ya existente.

## Validación pendiente

Los cambios de código y estructura están guardados en la rama `MiniMapa`. La validación final debe hacerse en Unity 6 y en el navegador:

1. Confirmar que la cámara cenital existente se registra y se recibe.
2. Confirmar que el mapa aparece automáticamente en tamaño compacto.
3. Ampliar y reducir el mapa y verificar que se conserva el mismo encuadre.
4. Comprobar zoom, desplazamiento y seguimiento.
5. Entrar al Editor y salir; verificar ocultación y restauración del zoom.
6. Verificar escritorio, tablet y móvil.

No se declara compilación ni prueba de ejecución hasta completar estas comprobaciones.
