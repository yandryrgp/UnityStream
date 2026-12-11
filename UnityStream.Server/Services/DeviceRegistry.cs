using UnityStream.Server.Models;

namespace UnityStream.Server.Services;

/// <summary>
/// Thread-safe in-memory registry. Returned values are snapshots and are never mutated
/// after being published, avoiding races on mutable objects inside a concurrent collection.
/// </summary>
public sealed class DeviceRegistry
{
    private static readonly TimeSpan OfflineAfter = TimeSpan.FromSeconds(15);
    private readonly object _sync = new();
    private readonly Dictionary<Guid, DeviceInfo> _devices = [];

    // ── Registration and heartbeat ────────────────────────────────────────
    public DeviceInfo Register(RegisterDeviceRequest request, string ipAddress)
    {
        var now = DateTimeOffset.UtcNow;

        lock (_sync)
        {
            var registeredAt = _devices.TryGetValue(request.DeviceId, out var existing)
                ? existing.RegisteredAt
                : now;

            var device = new DeviceInfo
            {
                Id = request.DeviceId,
                Name = request.DeviceName,
                ApplicationVersion = request.ApplicationVersion,
                IpAddress = ipAddress,
                Status = "Online",
                RegisteredAt = registeredAt,
                LastSeenUtc = now
            };

            _devices[request.DeviceId] = device;
            return Clone(device);
        }
    }

    public bool Heartbeat(Guid deviceId, string ipAddress)
    {
        lock (_sync)
        {
            if (!_devices.TryGetValue(deviceId, out var existing))
                return false;

            _devices[deviceId] = new DeviceInfo
            {
                Id = existing.Id,
                Name = existing.Name,
                ApplicationVersion = existing.ApplicationVersion,
                IpAddress = ipAddress,
                Status = "Online",
                RegisteredAt = existing.RegisteredAt,
                LastSeenUtc = DateTimeOffset.UtcNow
            };

            return true;
        }
    }

    // ── Read and remove registered devices ────────────────────────────────
    public List<DeviceInfo> GetAll()
    {
        var now = DateTimeOffset.UtcNow;

        lock (_sync)
        {
            return _devices.Values
                .Select(device => new DeviceInfo
                {
                    Id = device.Id,
                    Name = device.Name,
                    ApplicationVersion = device.ApplicationVersion,
                    IpAddress = device.IpAddress,
                    Status = now - device.LastSeenUtc <= OfflineAfter
                        ? "Online"
                        : "Offline",
                    RegisteredAt = device.RegisteredAt,
                    LastSeenUtc = device.LastSeenUtc
                })
                .OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public bool Remove(Guid deviceId)
    {
        lock (_sync)
            return _devices.Remove(deviceId);
    }

    // ── Defensive snapshot creation ───────────────────────────────────────
    private static DeviceInfo Clone(DeviceInfo device) => new()
    {
        Id = device.Id,
        Name = device.Name,
        ApplicationVersion = device.ApplicationVersion,
        IpAddress = device.IpAddress,
        Status = device.Status,
        RegisteredAt = device.RegisteredAt,
        LastSeenUtc = device.LastSeenUtc
    };
}
