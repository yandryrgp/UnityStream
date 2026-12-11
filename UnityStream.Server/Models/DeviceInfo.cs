namespace UnityStream.Server.Models;

/// <summary>Información de identificación, conexión y actividad de un dispositivo registrado.</summary>
public class DeviceInfo
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string ApplicationVersion { get; set; } = "1.0.0";

    public string IpAddress { get; set; } = string.Empty;

    public string Status { get; set; } = "Offline";

    public DateTimeOffset RegisteredAt { get; set; }

    public DateTimeOffset LastSeenUtc { get; set; }
}
