# UnityStream — Informe de auditoría documental

**Fecha:** 10 de diciembre de 2026  
**Rama auditada:** \`feature/remote-scene-placement\`  
**Commit:** \`e6ac4088bbe014137cd11daa8157b5b90fbe0969\`  
**Versión declarada:** 0.12.0

## 1. Método y alcance

Se inspeccionó el árbol de archivos y los fuentes de la rama indicada, incluyendo servidor, cliente Unity, visor web, editor remoto y cliente Windows Forms.

No se modificó ni compiló el código fuente como parte de esta auditoría. Las conclusiones describen la implementación estática encontrada y no sustituyen pruebas de ejecución.

Se excluyeron del alcance documental los proyectos \`UnityStream.Desktop\`, \`UnityStream.Example.WinForms\` y \`UnityStream.Shared\`.

## 2. Hallazgos confirmados

| Área | Hallazgo |
|---|---|
| Servidor | ASP.NET Core sobre .NET 8. |
| API | Minimal API HTTP para registro, heartbeat, inventario y métricas. |
| Señalización | WebSocket nativo con mensajes JSON. |
| Multimedia | WebRTC directo entre emisor y espectador. |
| Registro | Diccionario en memoria; no hay persistencia de dispositivos. |
| Heartbeat | 5 s por defecto en Unity; estado Offline después de 15 s. |
| Espectadores | Una sesión publisher por dispositivo y límite configurable en Unity de hasta 32 viewers. |
| Cámaras | Fuentes dedicadas marcadas con UnityStreamCaptureCamera. |
| Multicámara | Selección independiente por espectador. |
| Calidad | Tres perfiles y adaptación local/de red. |
| Grabación | MediaRecorder, pistas clonadas e IndexedDB local. |
| Formato de grabación | MP4 solo si el navegador declara soporte. |
| Anotaciones | Canvas local; no se persisten ni se integran en la grabación. |
| Editor remoto | WebRTC DataChannel y permiso de edición exclusivo por emisor. |
| Perfil | Métricas y eventos en memoria. |
| PWA | Manifiesto disponible; no se encontró service worker en el árbol inspeccionado. |

## 3. Correcciones respecto a documentación conceptual anterior

No se deben describir como implementados:

- SignalR.
- SQLite.
- Persistencia del inventario de dispositivos en base de datos.
- Grabación centralizada en el servidor.
- Sincronización de anotaciones entre espectadores.
- Funcionamiento offline garantizado de la PWA.
- Autenticación de usuarios o autorización robusta por identidad.
- STUN/TURN preconfigurado.

El servidor usa WebSocket nativo para señalización y mantiene el registro/telemetría en memoria.

## 4. Estado de validación

El código contiene las funcionalidades descritas, pero el README de la rama mantiene pruebas importantes como pendientes:

- Prueba real en Unity Editor 6000.0.
- Build Windows del emisor.
- Pruebas simultáneas de varios emisores.
- Pruebas de 4–10 espectadores simultáneos.
- Medición de CPU, GPU, FPS, bitrate, RTT y pérdida.

El campo \`maxViewers\` permite configurar un máximo de 32, pero no demuestra que el hardware pueda sostener ese número.

La aplicación UnityStream.WinForms también requiere validación de compilación y ejecución en el entorno objetivo según el estado declarado en el README.

## 5. Desfase documental detectado

El manual existente \`unity-client-guide.md\` declara versión 0.11.0, mientras que el manifiesto UPM y los proyectos de servidor/WinForms inspeccionados declaran 0.12.0.

La documentación nueva de arquitectura y visor debe considerarse la referencia de la versión 0.12.0 auditada. Los manuales anteriores deben revisarse cuando se modifiquen sus instrucciones específicas.

## 6. Diferencia entre ramas

En la fecha de auditoría:

- \`master\`: \`12ebfeaca249f9003c2815bcfb7417c266825f89\`.
- \`v1.0-stable\`: \`12ebfeaca249f9003c2815bcfb7417c266825f89\`.
- \`feature/remote-scene-placement\`: \`e6ac4088bbe014137cd11daa8157b5b90fbe0969\`.

La rama de trabajo documental estaba 248 commits por delante de master. Por ello, las características del editor remoto y las mejoras del visor aquí descritas corresponden a la rama feature, no necesariamente a la versión estable.

## 7. Recomendaciones técnicas

1. Ejecutar pruebas reales de Unity Editor y build Windows.
2. Medir el comportamiento con varios espectadores y cámaras.
3. Validar grabación MP4 en las versiones de Chrome y Edge objetivo.
4. Comprobar el almacenamiento IndexedDB y sus límites.
5. Añadir autenticación y autorización antes de salir de la LAN privada.
6. Configurar HTTPS/WSS y revisar ICE/STUN/TURN según la topología.
7. Evaluar la sustitución o actualización de Unity WebRTC 3.0.0 deprecated.
8. Alinear los manuales existentes con la versión 0.12.0.
