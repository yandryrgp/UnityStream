# Línea base estable

## Referencia

La rama `stable` conserva una instantánea de referencia del proyecto Streaming Unity después de la actualización de la documentación general y de la primera pasada de documentación y formato de código C#.

- Rama de desarrollo de origen: `feature/remote-scene-placement`.
- Commit de código documentado: `870f65633fbcc88fe1d93b540b271aa674507627`.
- Alcance de esta primera pasada: documentación XML, comentarios de intención y formato de cinco archivos C#.
- La rama `stable` es una referencia conservadora; no sustituye las ramas de desarrollo.

## Cambios incluidos

La línea base contiene la reorganización y documentación del repositorio, además de las mejoras en:

- `UnityStream.Server/Models/DeviceInfo.cs`
- `UnityStream.Server/Models/RegisterDeviceRequest.cs`
- `UnityStream.Server/Services/DeviceRegistry.cs`
- `UnityStream.Client/Runtime/UnityStreamConfiguration.cs`
- `UnityStream.Client/Runtime/UnityStreamCaptureCamera.cs`

También incluye los documentos de arquitectura, organización del código, páginas web y convenciones de formato.

## Comportamiento preservado

Esta etapa se limitó a comentarios XML, comentarios explicativos y formato. No se pretendió modificar endpoints, mensajes de señalización, nombres de propiedades, configuración INI, captura de cámaras ni comportamiento de conexión.

## Estado de validación

- Publicación en GitHub: verificada.
- Rama de referencia: se crea `stable` apuntando al commit documentado y a esta documentación.
- Compilación .NET: no ejecutada en esta etapa.
- Pruebas en Unity Editor y transmisión real: pendientes.
- Validación en navegadores y dispositivos: pendiente.

Por tanto, esta referencia debe entenderse como un punto estable de código y documentación para continuar el trabajo, no como una certificación de producción ni como garantía de compatibilidad en todas las plataformas.

## Regla para futuras promociones

Los cambios nuevos deben desarrollarse en ramas de trabajo. Antes de actualizar `stable`, revisar el diff, compilar los proyectos afectados y ejecutar las pruebas funcionales correspondientes. No promover cambios de señalización, WebRTC, grabación o editor remoto sin validar el flujo completo.
