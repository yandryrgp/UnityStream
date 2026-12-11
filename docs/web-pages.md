# Páginas web alojadas por UnityStream.Server

Las tres páginas `index.html` del frontend no son duplicados. ASP.NET Core sirve cada archivo desde una ruta diferente dentro de `wwwroot`.

## Mapa de rutas

| URL | Archivo | Uso |
|---|---|---|
| `/` | `UnityStream.Server/wwwroot/index.html` | Dashboard: consultar emisores y acceder a una transmisión. |
| `/profile/` | `UnityStream.Server/wwwroot/profile/index.html` | Monitor técnico: métricas, dispositivos, cámaras, sesiones y eventos. |
| `/viewer/` | `UnityStream.Server/wwwroot/viewer/index.html` | Visor: recibir vídeo WebRTC y utilizar controles de supervisión. |

## 1. Dashboard — `/`

Es el punto de entrada web. Presenta el inventario de dispositivos registrados y permite acceder a una transmisión. No reemplaza al monitor técnico ni al reproductor.

## 2. Perfil — `/profile/`

Es una vista de diagnóstico. Consulta el endpoint `GET /api/profile/metrics` y representa información que el servidor mantiene en memoria, como dispositivos, publishers, viewers, sesiones, muestras y eventos.

Los datos de telemetría son volátiles y pueden desaparecer al reiniciar el servidor.

## 3. Visor — `/viewer/`

Es el reproductor de una sesión. Gestiona la conexión viewer, la recepción WebRTC, las cámaras disponibles, las estadísticas, la grabación/reproducción local y las herramientas de edición remota que estén habilitadas.

Recursos propios:

```text
wwwroot/viewer/
├── index.html
├── css/
│   ├── viewer-shell.css
│   ├── viewer-app.css
│   └── mobile-experience.css
└── js/
    └── viewer-app.js
```

## Reglas para mantener las páginas

- No renombrar ni mover estos archivos sin actualizar los endpoints, enlaces y rutas relativas.
- Mantener los IDs HTML que consume JavaScript; son parte del contrato interno de la página.
- Al extraer CSS o JavaScript embebido de Dashboard o Perfil, conservar orden de carga, alcance de estilos y comportamiento.
- No copiar la lógica del visor al Dashboard o Perfil. Enlazar a la ruta correspondiente.
- Verificar acceso directo a cada URL, recarga del navegador y navegación entre páginas después de cualquier cambio.

## Prueba manual mínima

1. Iniciar `UnityStream.Server`.
2. Abrir `http://localhost:5080/`.
3. Abrir `http://localhost:5080/profile/`.
4. Abrir `http://localhost:5080/viewer/` con un identificador de emisor válido según el flujo de la aplicación.
5. Confirmar que cada página carga sus recursos y que la consola del navegador no muestra errores de rutas.
