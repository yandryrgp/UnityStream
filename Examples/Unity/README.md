# Ejemplo Unity 6: publicar cámaras con UnityStream

Este ejemplo muestra la integración del paquete oficial `UnityStream.Client`. La publicación y el registro están concentrados en un solo componente: `UnityStreamClient`.

## Requisitos

- Unity 6 (6000.0).
- Paquete `com.unity.webrtc 3.0.0`.
- Paquete local `UnityStream.Client`.
- UnityStream.Server ejecutándose y accesible en la misma LAN.

## Instalación

1. Abre el proyecto en Unity 6.
2. Abre **Window → Package Manager**.
3. Pulsa **+ → Add package from disk...** y selecciona `UnityStream.Client/package.json`.
4. Espera a que Unity resuelva la dependencia WebRTC.
5. Crea un GameObject vacío llamado `UnityStream`.
6. Añade únicamente el componente **UnityStreamClient**.
7. Configura **Server Base Url**, por ejemplo `http://192.168.1.50:5080`.
8. Abre **Tools → UnityStream → Panel de control → Cámaras** y genera prefabs dedicados de captura.
9. Arrastra los prefabs a la escena. No uses ni registres la cámara principal del juego.
10. Registra las cámaras con `UnityStreamCaptureCamera` y selecciona la cámara predeterminada antes de ejecutar la escena.

## Separación de cámaras

Las cámaras de UnityStream son fuentes exclusivas de transmisión, independientes de la cámara que muestra el juego. El selector del espectador solo cambia la pista WebRTC; no cambia la cámara activa de gameplay. Las cámaras de captura se deshabilitan cuando no tienen espectadores.

## Visualizar

1. Inicia UnityStream.Server.
2. Ejecuta la escena Unity y confirma que el emisor aparece Online.
3. Abre el centro de monitoreo en `http://<servidor>:5080/` o utiliza la aplicación de escritorio.
4. Selecciona el dispositivo para abrir su visor.
5. Para probar multi-viewer, abre el mismo emisor en varios visores y cambia la cámara de forma independiente.

## Importante

- No agregues un componente separado `UnityStreamPublisher`: su funcionalidad ya forma parte de `UnityStreamClient`.
- `localhost` solo funciona cuando Unity y el servidor están en el mismo equipo. En otros equipos utiliza la IP LAN del servidor.
- TCP 5080 se utiliza como puerto HTTP y señalización del ejemplo. WebRTC negocia además tráfico UDP dinámico entre emisor y visor.
- El objetivo de 4–10 espectadores requiere pruebas de capacidad en una build real; no es una garantía.
- Unity WebRTC 3.0.0 está deprecated. Evalúa una alternativa mantenida antes de producción.

## Manuales oficiales

- [Manual del cliente Unity 6](../../docs/unity-client-guide.md)
- [Manual del servidor](../../docs/server-guide.md)
- [Protocolo de señalización](../../docs/signaling-protocol.md)
