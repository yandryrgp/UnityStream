namespace UnityStream.Server.Models;

public class RegisterDeviceRequest
{
    public Guid DeviceId { get; set; }

    public string DeviceName { get; set; } = string.Empty;

    public string ApplicationVersion { get; set; } = "1.0.0";
}
