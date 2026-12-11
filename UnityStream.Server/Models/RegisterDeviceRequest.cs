namespace UnityStream.Server.Models;

/// <summary>
/// Contiene los datos enviados por un cliente al solicitar su registro en el servidor.
/// </summary>
public class RegisterDeviceRequest
{
    /// <summary>Identificador único que el cliente asigna a su dispositivo.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>Nombre que se mostrará para identificar al cliente.</summary>
    public string DeviceName { get; set; } = string.Empty;

    /// <summary>Versión de la aplicación cliente que solicita el registro.</summary>
    public string ApplicationVersion { get; set; } = "1.0.0";
}
