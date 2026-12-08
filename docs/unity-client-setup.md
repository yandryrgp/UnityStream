# Configuración del emisor Unity 6

Este documento se conserva como acceso rápido para proyectos existentes. El manual completo y actualizado es:

**[Manual oficial UnityStream Client for Unity 6](unity-client-guide.md)**

## Inicio rápido

1. Requisitos: Unity 6000.0, paquete `com.unity.webrtc 3.0.0` y UnityStream.Server accesible en la LAN.
2. Instala `UnityStream.Client/package.json` mediante **Window → Package Manager → Add package from disk**.
3. Crea un GameObject y añade un único componente **UnityStreamClient**.
4. En **Server Base Url**, introduce la URL del servidor, por ejemplo `http://192.168.1.20:5080`.
5. Abre **Tools → UnityStream → Panel de control → Cámaras** y crea los prefabs dedicados de captura.
6. Arrastra las cámaras de captura a la escena. No registres ni modifiques la cámara del jugador (`MainCamera`).
7. Registra las cámaras dedicadas con **Agregar selección** o **Detectar escena** y selecciona **Cámara predeterminada**.
8. Inicia el servidor y ejecuta Play Mode.

## Importante: componente único

La publicación está integrada en `UnityStreamClient`. No agregues el antiguo componente `UnityStreamPublisher`. Si una escena migrada conserva una referencia antigua o muestra **Missing (Mono Script)**, elimínala y conserva un único `UnityStreamClient`.

## Separación entre juego y transmisión

Utiliza únicamente GameObjects con `UnityStreamCaptureCamera` en la lista de cámaras. El cliente no utiliza `Camera.main` como alternativa. Las cámaras dedicadas permanecen deshabilitadas en reposo y se habilitan solo durante la captura; la cámara de gameplay no se modifica.

## Valores iniciales recomendados

- Resolución: 1280 × 720.
- Perfil: Performance.
- Heartbeat: 5 segundos.
- Reconexión automática: habilitada.
- Máximo de espectadores: 10 (límite configurable, no garantía de rendimiento).

## Referencias

- [Manual oficial del servidor](server-guide.md)
- [Manual oficial del cliente Unity 6](unity-client-guide.md)
- [Protocolo de señalización](signaling-protocol.md)
- [Ejemplo Unity 6](../Examples/Unity/README.md)

La capacidad de 4–10 espectadores es un objetivo de prueba. Valida Editor y build Windows, y mide CPU/GPU, FPS y ancho de banda antes de usarlo en producción. Unity WebRTC 3.0.0 está deprecated; revisa compatibilidad y mantenimiento de la dependencia.
