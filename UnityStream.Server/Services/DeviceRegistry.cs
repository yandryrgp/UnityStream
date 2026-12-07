using System.Collections.Concurrent;
using UnityStream.Server.Models;

namespace UnityStream.Server.Services;

public class DeviceRegistry
{
    private readonly ConcurrentDictionary<Guid, DeviceInfo> _devices = new();

    private static readonly TimeSpan Timeout =
        TimeSpan.FromSeconds(15);

    public DeviceInfo Register(
        RegisterDeviceRequest request,
        string ipAddress)
    {
        var now = DateTimeOffset.UtcNow;

        return _devices.AddOrUpdate(
            request.DeviceId,
            id => new DeviceInfo
            {
                Id = id,
                Name = request.DeviceName,
                ApplicationVersion = request.ApplicationVersion,
                IpAddress = ipAddress,
                Status = "Online",
                RegisteredAt = now,
                LastSeenUtc = now
            },
            (id, existing) =>
            {
                existing.Name = request.DeviceName;
                existing.ApplicationVersion = request.ApplicationVersion;
                existing.IpAddress = ipAddress;
                existing.Status = "Online";
                existing.LastSeenUtc = now;

                return existing;
            });
    }

    public bool Heartbeat(Guid deviceId, string ipAddress)
    {
        if (!_devices.TryGetValue(deviceId, out var device))
            return false;

        device.LastSeenUtc = DateTimeOffset.UtcNow;
        device.IpAddress = ipAddress;
        device.Status = "Online";

        return true;
    }

    public List<DeviceInfo> GetAll()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var device in _devices.Values)
        {
            device.Status =
                now - device.LastSeenUtc <= Timeout
                    ? "Online"
                    : "Offline";
        }

        return _devices.Values
            .OrderBy(x => x.Name)
            .ToList();
    }

    public bool Remove(Guid deviceId)
    {
        return _devices.TryRemove(deviceId, out _);
    }
}
