using UnityStream.Server.Models;

namespace UnityStream.Server.Services;

/// <summary>
/// Mantiene en memoria el registro de dispositivos y sincroniza el acceso concurrente.
/// Los métodos de consulta devuelven copias para evitar exponer el estado interno.
/// </summary>
public sealed class DeviceRegistry
{
    private static readonly TimeSpan OfflineAfter = TimeSpan.FromSeconds(15);
    private readonly object _sync = new();
    private readonly Dictionary<Guid, DeviceInfo> _devices = [];

    /// <summary>Registra un dispositivo o actualiza sus datos de conexión.</summary>
    /// <param name="request">Datos de identificación enviados por el cliente.</param>
    /// <param name="ipAddress">Dirección IP observada por el servidor.</param>
    /// <returns>Una copia de la información registrada.</returns>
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

    /// <summary>Actualiza la actividad y la dirección IP de un dispositivo registrado.</summary>
    /// <param name="deviceId">Identificador del dispositivo.</param>
    /// <param name="ipAddress">Dirección IP observada en el heartbeat.</param>
    /// <returns><see langword="true"/> si el dispositivo existe; de lo contrario, <see langword="false"/>.</returns>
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

    /// <summary>Obtiene una instantánea ordenada de los dispositivos registrados.</summary>
    /// <remarks>El estado se calcula según la última actividad y el umbral de inactividad configurado.</remarks>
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

    /// <summary>Elimina del registro el dispositivo indicado.</summary>
    /// <param name="deviceId">Identificador del dispositivo que se eliminará.</param>
    /// <returns><see langword="true"/> si se eliminó un registro; de lo contrario, <see langword="false"/>.</returns>
    public bool Remove(Guid deviceId)
    {
        lock (_sync)
            return _devices.Remove(deviceId);
    }

    // Crea una copia defensiva para que los consumidores no modifiquen el estado interno.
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
