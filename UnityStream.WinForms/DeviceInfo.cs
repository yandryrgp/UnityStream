namespace UnityStream.WinForms;

public sealed class DeviceInfo
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ApplicationVersion { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string Status { get; set; } = "Offline";
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset LastSeenUtc { get; set; }
}
