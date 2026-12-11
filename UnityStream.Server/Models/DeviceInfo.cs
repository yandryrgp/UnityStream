namespace UnityStream.Server.Models;

/// <summary>
/// Representa la información de identificación, conexión y actividad de un dispositivo registrado.
/// </summary>
public class DeviceInfo
{
    /// <summary>Identificador único del dispositivo.</summary>
    public Guid Id { get; set; }

    /// <summary>Nombre visible del dispositivo.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Versión de la aplicación cliente.</summary>
    public string ApplicationVersion { get; set; } = "1.0.0";

    /// <summary>Dirección IP observada por el servidor.</summary>
    public string IpAddress { get; set; } = string.Empty;

    /// <summary>Estado de conexión mostrado por el registro.</summary>
    public string Status { get; set; } = "Offline";

    /// <summary>Fecha y hora del primer registro del dispositivo.</summary>
    public DateTimeOffset RegisteredAt { get; set; }

    /// <summary>Fecha y hora UTC de la última actividad recibida.</summary>
    public DateTimeOffset LastSeenUtc { get; set; }
}
