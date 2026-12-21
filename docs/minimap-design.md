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

## Componentes reutilizados

- `UnityStreamRemoteSceneEditor`: cámara cenital, seguimiento de la cámara principal, zoom, desplazamiento y estado de mapa.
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

No se generan terrenos, coordenadas, objetos, sprites ni snapshots separados. El mapa muestra exactamente la imagen producida por la cámara cenital ya existente.

## Validación pendiente

Los cambios de código y estructura están guardados en la rama `MiniMapa`. La validación final debe hacerse en Unity 6 y en el navegador:

1. Confirmar que la cámara cenital existente se registra y se recibe.
2. Confirmar que el mapa aparece automáticamente en tamaño compacto.
3. Ampliar y reducir el mapa y verificar que se conserva el mismo encuadre.
4. Comprobar zoom, desplazamiento y seguimiento.
5. Entrar al Editor y salir; verificar ocultación y restauración del zoom.
6. Verificar escritorio, tablet y móvil.

No se declara compilación ni prueba de ejecución hasta completar estas comprobaciones.
