# Editor remoto de escena (primera etapa)

Esta funcionalidad permite colocar prefabs, seleccionar los objetos creados desde el editor y moverlos haciendo clic directamente sobre el vídeo del visor web.

## Componentes añadidos

- `UnityStreamClient`: abre un canal WebRTC DataChannel independiente por espectador (`unitystream-scene-control`). Los mensajes recibidos se pasan a la cola de Unity y se procesan desde `Update`.
- `UnityStreamRemoteSceneEditor`: catálogo de prefabs permitidos, raycasts con la cámara que transmite a ese espectador y operaciones de colocar/seleccionar/mover.
- `UnityStream.Server/wwwroot/viewer/index.html`: panel Editor escena, modos Colocar/Seleccionar/Mover y conversión de clic a coordenadas normalizadas del vídeo, respetando `object-fit: contain/cover`.

## Configuración en Unity

1. Actualiza el paquete UnityStream Client con esta rama.
2. En la escena que emite vídeo, crea un GameObject llamado por ejemplo `RemoteSceneEditor`.
3. Añade el componente `UnityStreamRemoteSceneEditor`.
4. Asigna el componente `UnityStreamClient` al campo Stream Client (si no lo asignas, se busca automáticamente).
5. En Allowed Prefabs, agrega cada prefab permitido:
   - `id`: identificador corto único, por ejemplo `crate`.
   - `prefab`: prefab que se podrá instanciar.
6. Configura Placement Layers para incluir el terreno y las superficies sobre las que se permitirá colocar. Esas superficies deben tener Collider.
7. La cámara que usa el espectador debe ser la cámara que renderiza el vídeo. El raycast utiliza la cámara asociada a esa sesión.
8. Ejecuta la escena y abre el visor web. Cuando el DataChannel esté abierto, pulsa **Editor escena**.

## Uso

- **Colocar**: selecciona un prefab del catálogo y haz clic en el terreno. Unity lanza un raycast desde la cámara del espectador y crea el prefab en el punto de impacto.
- **Seleccionar**: haz clic en un objeto que haya sido creado por este editor.
- **Mover**: con un objeto seleccionado, haz clic en otra superficie para moverlo.

El editor corrige el letterboxing del vídeo y transforma el clic a coordenadas de viewport. Los objetos deben tener Collider para poder seleccionarlos. El terreno debe tener Collider para recibir colocaciones. La selección es independiente por espectador.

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

Si el clic no produce impacto, comprueba que el Collider está habilitado y que su layer está incluido en Placement Layers.
