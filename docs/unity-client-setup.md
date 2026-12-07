# Configuración del emisor Unity 6

## Requisitos

- Unity Editor 6000.0.
- Windows x64 para el primer prototipo.
- El equipo Unity y el PC de supervisión deben estar en la misma LAN.
- UnityStream.Server debe estar ejecutándose y accesible por IP.

## Instalar UnityStream.Client

En el proyecto Unity, abre **Window > Package Management > Package Manager** y selecciona **Add package from disk**. Busca el archivo `UnityStream.Client/package.json` de este repositorio.

El paquete declara `com.unity.webrtc 3.0.0` y referencia el assembly `Unity.WebRTC`.

> Aviso: Unity ha marcado su paquete WebRTC como deprecated. La versión 3.0.0 declara Unity 6000.0 en su manifest y se utiliza aquí para un prototipo inicial sobre el Editor actual del proyecto. No tratar esta combinación como una base de producción sin probarla en el Editor y en una build Windows. Unity recomienda evaluar Unity Render Streaming como alternativa; su tabla pública de compatibilidad no enumera Unity 6, así que no se ha sustituido automáticamente.

## Configurar la escena

1. Crea un GameObject vacío llamado `UnityStream`.
2. Añade el componente `UnityStreamClient`.
3. Añade el componente `UnityStreamPublisher`.
4. Arrastra la cámara que quieres transmitir al campo **Capture Camera**. Si se deja vacío, se intenta usar `Camera.main`.
5. En **Server Base Url**, introduce la IP LAN del servidor, por ejemplo `http://192.168.1.20:5080`.
6. Mantén inicialmente 1280×720.
7. Ejecuta el servidor y luego Play en Unity.

El componente publisher registra el emisor, abre WebSocket en `/ws/signaling`, crea un PeerConnection al entrar un visor y publica la cámara por WebRTC. El servidor solo retransmite SDP/ICE; no recibe los paquetes de vídeo.

## Abrir el vídeo desde WPF

1. Inicia Unity y espera a que aparezca como Online.
2. En la consola WPF, conecta con la misma URL del servidor.
3. Pulsa **Ver vídeo** en la fila del emisor.

## Prueba de red

La primera prueba utiliza ICE sin servidores STUN/TURN, para conexiones directas dentro de la misma LAN. Si los equipos están en VLAN separadas, detrás de NAT o con firewall restrictivo, habrá que revisar rutas/puertos y valorar STUN/TURN.

Permite el puerto TCP 5080 en el firewall de Windows solo para el perfil de red privada y la subred local. El transporte de medios WebRTC usa puertos UDP dinámicos negociados por ICE; el puerto HTTP del servidor no es el puerto de vídeo.

## Limitación actual

El publisher admite una sesión de visor a la vez por emisor. La infraestructura de señalización permite ampliar el modelo posteriormente. La prueba de vídeo real debe ejecutarse en tu Unity Editor y build Windows; no se puede confirmar solo desde GitHub.
