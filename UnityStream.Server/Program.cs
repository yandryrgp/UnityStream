using UnityStream.Server.Models;
using UnityStream.Server.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddSingleton<SignalingBroker>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(25)
});

app.MapGet("/", () => Results.Ok(new
{
    Application = "UnityStream.Server",
    Version = "0.2.0",
    Status = "Running",
    Timestamp = DateTimeOffset.UtcNow
}));

app.MapPost("/api/devices/register",
    (RegisterDeviceRequest request, HttpContext context, DeviceRegistry registry) =>
    {
        if (request.DeviceId == Guid.Empty)
            return Results.BadRequest("DeviceId inválido.");

        if (string.IsNullOrWhiteSpace(request.DeviceName))
            return Results.BadRequest("DeviceName es obligatorio.");

        if (request.DeviceName.Length > 100 ||
            string.IsNullOrWhiteSpace(request.ApplicationVersion) ||
            request.ApplicationVersion.Length > 30)
            return Results.BadRequest("Datos demasiado largos o incompletos.");

        var ip = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "Unknown";
        return Results.Ok(registry.Register(request, ip));
    });

app.MapPost("/api/devices/{id:guid}/heartbeat",
    (Guid id, HttpContext context, DeviceRegistry registry) =>
    {
        var ip = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "Unknown";
        return registry.Heartbeat(id, ip)
            ? Results.Ok(new { Status = "Online" })
            : Results.NotFound(new { Error = "Device not registered" });
    });

app.MapGet("/api/devices", (DeviceRegistry registry) => Results.Ok(registry.GetAll()));

app.MapDelete("/api/devices/{id:guid}", (Guid id, DeviceRegistry registry) =>
    registry.Remove(id) ? Results.NoContent() : Results.NotFound());

app.Map("/ws/signaling", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("WebSocket connection required.");
        return;
    }

    var role = context.Request.Query["role"].ToString().ToLowerInvariant();
    var deviceIdText = context.Request.Query["deviceId"].ToString();

    if (role is not ("publisher" or "viewer") ||
        !Guid.TryParse(deviceIdText, out var deviceId))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("Valid role and deviceId query parameters are required.");
        return;
    }

    if (!context.RequestServices.GetRequiredService<DeviceRegistry>()
            .GetAll().Any(device => device.Id == deviceId))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("Device is not registered.");
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var broker = context.RequestServices.GetRequiredService<SignalingBroker>();
    await broker.HandleClientAsync(deviceId, role, socket, context.RequestAborted);
});

app.Run();
