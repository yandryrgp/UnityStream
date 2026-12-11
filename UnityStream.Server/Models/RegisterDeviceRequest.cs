namespace UnityStream.Server.Models;

/// <summary>Datos enviados por un cliente al solicitar su registro en el servidor.</summary>
public class RegisterDeviceRequest
{
    public Guid DeviceId { get; set; }

    public string DeviceName { get; set; } = string.Empty;

    public string ApplicationVersion { get; set; } = "1.0.0";
}
