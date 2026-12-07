using UnityStream.Server.Models;
using UnityStream.Server.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        Application = "UnityStream.Server",
        Version = "1.0.0",
        Status = "Running",
        Timestamp = DateTimeOffset.UtcNow
    });
});

app.MapPost("/api/devices/register",
    (RegisterDeviceRequest request,
     HttpContext context,
     DeviceRegistry registry) =>
    {
        if (request.DeviceId == Guid.Empty)
            return Results.BadRequest("DeviceId inválido.");

        if (string.IsNullOrWhiteSpace(request.DeviceName))
            return Results.BadRequest("DeviceName es obligatorio.");

        if (request.DeviceName.Length > 100 ||
            string.IsNullOrWhiteSpace(request.ApplicationVersion) ||
            request.ApplicationVersion.Length > 30)
            return Results.BadRequest("Datos demasiado largos o incompletos.");

        var ip = context.Connection.RemoteIpAddress?.ToString()
                 ?? "Unknown";

        var device = registry.Register(request, ip);

        return Results.Ok(device);
    });

app.MapPost("/api/devices/{id:guid}/heartbeat",
    (Guid id,
     HttpContext context,
     DeviceRegistry registry) =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString()
                 ?? "Unknown";

        var success = registry.Heartbeat(id, ip);

        return success
            ? Results.Ok(new { Status = "Online" })
            : Results.NotFound(new { Error = "Device not registered" });
    });

app.MapGet("/api/devices", (DeviceRegistry registry) =>
{
    return Results.Ok(registry.GetAll());
});

app.MapDelete("/api/devices/{id:guid}",
    (Guid id, DeviceRegistry registry) =>
    {
        return registry.Remove(id)
            ? Results.NoContent()
            : Results.NotFound();
    });

app.Run();
