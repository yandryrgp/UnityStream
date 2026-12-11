# Sistema de comandos remotos

## Centro de comandos flotante

El Centro de comandos está integrado como una ventana flotante en la pantalla de transmisión del visor, junto a las vistas de cámara. Se abre desde el botón de comandos de la barra inferior, se puede arrastrar por la pantalla y cerrar sin interrumpir WebRTC ni el editor remoto. Utiliza un WebSocket de tipo `controller` independiente, por lo que no consume una plaza de espectador ni modifica el componente UnityStreamRemoteSceneEditor.

El visor abre el canal de control para el mismo `deviceId` de la transmisión. Al conectar, Unity envía el catálogo de métodos publicados y la ventana genera automáticamente los controles y campos de parámetros. El historial se mantiene en memoria durante la sesión del navegador.

## Publicar métodos desde Unity

Añade `UnityStreamCommandAttribute.cs` y `UnityStreamCommandRegistry.cs` al proyecto UnityStream.Client (ya están incluidos en esta rama). En cualquier componente `MonoBehaviour` de una escena, marca los métodos públicos que quieras exponer:

```csharp
using UnityEngine;
using UnityStream.Client;

public class SimulatorCommands : MonoBehaviour
{
    [UnityStreamCommand("encender_motor", "Enciende el motor del simulador")]
    public void EncenderMotor()
    {
        Debug.Log("Motor encendido");
    }

    [UnityStreamCommand("cambiar_velocidad", "Establece la velocidad")]
    public void CambiarVelocidad(float velocidad)
    {
        Debug.Log("Velocidad: " + velocidad);
    }

    [UnityStreamCommand("seleccionar_modo", "Cambia el modo del simulador")]
    public void SeleccionarModo(string modo)
    {
        Debug.Log("Modo: " + modo);
    }
}
```

Cuando el Centro de comandos se conecta, el emisor descubre los métodos marcados en los componentes cargados, publica el catálogo y recibe las llamadas remotas. Si se conecta un nuevo Centro de comandos, el catálogo se vuelve a enviar.

## Tipos admitidos

- `string`
- `bool`
- `int`
- `long`
- `float`
- `double`
- Enumeraciones (`enum`)

Los métodos deben ser públicos, de instancia, no genéricos y síncronos. Cada nombre de comando debe ser único dentro de la escena cargada. Los comandos integrados de UnityStream (`get_status`, `pause_stream`, `resume_stream`, `reconnect`, `select_camera`, `set_quality`) están reservados.

La ejecución se realiza en el hilo principal de Unity porque la señalización entrante se procesa desde el ciclo de actualización del cliente. Los métodos expuestos deben terminar rápidamente; para operaciones largas, inicia una coroutine o tarea desde el propio método y devuelve el control inmediatamente. No se exponen métodos privados ni se permite ejecutar código arbitrario, shell o comandos del sistema operativo.

## Protocolo

1. El navegador abre `/ws/signaling?role=controller&deviceId=...`.
2. El servidor notifica al emisor con `controller_connected`.
3. Unity envía `command_catalog` al controlador.
4. El controlador envía `command` con `commandId`, `commandName` y `commandArguments` (un JSON con un array `values`).
5. Unity valida el nombre contra el catálogo de atributos, convierte los argumentos al tipo declarado e invoca el método.
6. Unity devuelve `command_result` con estado `executed` o `error`.

## Comandos integrados

| Nombre | Comportamiento |
|---|---|
| `get_status` | Devuelve Device ID, estado de conexión, espectadores conectados y cámaras activas. |
| `pause_stream` | Pausa el vídeo para el visor que envió el comando, conservando la conexión WebRTC. |
| `resume_stream` | Reanuda el vídeo para ese visor. |
| `reconnect` | Solicita la reconexión del emisor con el servidor. |
| `select_camera` | Selecciona la cámara indicada mediante `cameraId`. |
| `set_quality` | Aplica el perfil indicado mediante `quality`. |

## Límites y seguridad

- No se añaden cuentas, contraseñas ni tokens.
- El servidor sólo enruta el comando a un emisor asociado al mismo Device ID.
- No existe autenticación de usuario: no publiques el servidor en redes no confiables sin protegerlo en la infraestructura.
- Utiliza HTTPS/WSS al exponerlo fuera de una red local confiable.
- El historial de comandos no es persistente y desaparece al cerrar o recargar el Centro de comandos.
- La compilación de Unity y las pruebas de ejecución deben realizarse en el proyecto Unity real; los cambios publicados en GitHub no equivalen a una compilación validada.
