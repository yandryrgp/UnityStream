# Ejemplo Unity 6: publicar una cámara

Este ejemplo utiliza el paquete UPM que ya existe en `UnityStream.Client`; no duplica el código del SDK.

## Requisitos

- Unity 6 (6000.0)
- Paquete `com.unity.webrtc` 3.0.0 instalado en el proyecto
- Paquete local `UnityStream.Client`
- Servidor UnityStream ejecutándose en la misma LAN

## Instalación

1. Abre el proyecto en Unity 6.
2. Abre **Window > Package Manager**.
3. Pulsa **+ > Add package from disk...** y selecciona `UnityStream.Client/package.json`.
4. Si Unity no puede descargar `com.unity.webrtc`, revisa la conectividad HTTPS hacia `download.packages.unity.com`, proxy y firewall. El paquete debe estar instalado antes de compilar los scripts.
5. En la escena crea un GameObject llamado `UnityStreamPublisher`.
6. Añade los componentes `UnityStreamClient` y `UnityStreamPublisher` desde **Add Component**.
7. En el componente `UnityStreamClient`, configura Server Base Url con la URL del servidor, por ejemplo `http://192.168.1.50:5080`.
8. En `UnityStreamPublisher`, configura la misma URL y asigna la cámara que deseas transmitir. Si dejas la cámara vacía, el componente intenta usar `Camera.main`.
9. Configura la resolución de captura (por defecto 1280 × 720).
10. Ejecuta la escena. La consola debe mostrar que el publisher se conectó al servidor.

## Visualizar el stream

En el WPF oficial o Windows Forms, conecta a la misma URL del servidor y pulsa **Ver vídeo** en el dispositivo Unity. Para probar el modo multi-viewer, abre el mismo dispositivo desde dos o más clientes de escritorio al mismo tiempo.

## Notas

- `localhost` solo funciona si Unity y el servidor se ejecutan en la misma máquina. Para otros equipos utiliza la IP LAN del servidor.
- El servidor utiliza TCP 5080 para API y señalización WebSocket. WebRTC negocia además tráfico UDP dinámico entre emisor y visor.
- El publisher crea una conexión WebRTC independiente por espectador y reutiliza la captura de cámara. El objetivo de 4–10 espectadores simultáneos aún debe medirse con una build real; no es una garantía de rendimiento.
- Esta integración es un prototipo. La dependencia Unity WebRTC 3.0.0 está deprecated; valida compatibilidad y mantenimiento antes de usarla en producción.
