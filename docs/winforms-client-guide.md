# UnityStream.WinForms — Manual de operación

**Versión:** 0.12.0  
**Framework:** .NET 8 para Windows  
**Interfaz multimedia:** Microsoft WebView2

## 1. Propósito

UnityStream.WinForms es una aplicación Windows Forms independiente que permite consultar los emisores registrados en UnityStream.Server y abrir sus transmisiones usando el visor web compartido.

La aplicación no implementa un transporte multimedia propio. Cada vista WebView2 navega al visor servido por UnityStream.Server, que negocia WebRTC con el emisor Unity.

## 2. Requisitos

- Windows compatible con .NET 8.
- .NET 8 Runtime si se ejecuta una publicación dependiente del framework.
- Microsoft Edge WebView2 Runtime.
- Acceso de red al servidor UnityStream.
- Servidor y emisores accesibles mediante HTTP y WebRTC/ICE.

El proyecto declara \`net8.0-windows\`, \`UseWindowsForms=true\` y el paquete \`Microsoft.Web.WebView2 1.0.4370.26\`.

## 3. Pantalla principal

La ventana **Centro de supervisión** permite:

1. Introducir la URL base del servidor.
2. Pulsar **Conectar**.
3. Consultar el inventario de dispositivos mediante \`GET /api/devices/\`.
4. Actualizar el listado manualmente.
5. Ver el total de emisores, emisores Online y Offline.
6. Seleccionar una o varias filas.
7. Abrir un visor individual con doble clic.
8. Abrir las transmisiones seleccionadas en la ventana multistream.

La aplicación actualiza automáticamente el inventario cada cinco segundos después de conectar correctamente. El cliente HTTP utiliza un timeout de seis segundos.

## 4. Visor individual

La ventana individual crea un control WebView2 y navega a:

~~~text
<server-base-url>/viewer/?deviceId=<GUID>
~~~

Incluye:

- Nombre, IP e identificador del emisor.
- Estado del reproductor.
- Acción para reconectar navegando de nuevo al visor.
- Pantalla completa.
- Atajo F11 para alternar pantalla completa.
- Escape para salir de pantalla completa.

La reproducción, selector de cámara, calidad, grabación, anotaciones y editor dependen de las capacidades del visor web y del permiso asignado por el servidor.

## 5. Ventana multistream

La ventana multistream crea un WebView2 por cada emisor seleccionado.

La distribución se calcula según la cantidad de dispositivos y el tamaño de la ventana. Cada tarjeta muestra el nombre y el estado del emisor, junto con un botón **Ampliar** que abre una ventana de visor individual sin cerrar la cuadrícula.

Los navegadores WebView2 se inicializan de forma asíncrona. Al cerrar la ventana, la aplicación libera los controles WebView2 creados.

## 6. Consideraciones operativas

- La URL debe ser absoluta y utilizar HTTP o HTTPS.
- Para acceder desde otro equipo, no uses localhost: utiliza la IP o el nombre de red del servidor.
- La ventana principal consulta el inventario; el vídeo se recibe desde el visor web.
- El consumo de CPU/GPU aumenta con la cantidad de visores simultáneos.
- La capacidad práctica depende del equipo, la red y el número de sesiones WebRTC.
- No existe autenticación en la versión auditada del servidor.

## 7. Archivos principales

| Archivo | Responsabilidad |
|---|---|
| \`Program.cs\` | Punto de entrada de Windows Forms. |
| \`MainForm.cs\` | Conexión HTTP, inventario y apertura de visores. |
| \`ViewerForm.cs\` | Visor individual WebView2. |
| \`MultiStreamForm.cs\` | Cuadrícula multistream y apertura de vistas ampliadas. |
| \`DeviceInfo.cs\` | Modelo local de datos del dispositivo. |
| \`UnityStream.WinForms.csproj\` | Configuración de compilación y dependencias. |
