using Microsoft.AspNetCore.Authentication.Cookies;
using UnityStream.Server.Models;
using UnityStream.Server.Services;

// ── Configuración de servicios y arranque de la aplicación ───────────────
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".UnityStream.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(options =>
    options.AddPolicy("Administrator", policy => policy.RequireRole("Administrator")));

builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddSingleton<SignalingBroker>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// ── Documentación de la API disponible en desarrollo ─────────────────────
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
app.UseAuthentication();
app.UseAuthorization();

// ── Comprobación de estado y registro técnico de emisores Unity ───────────
app.MapGet("/", () => Results.Ok(new
{
    Application = "UnityStream.Server",
    Version = "0.12.0",
    Status = "Running",
    Timestamp = DateTimeOffset.UtcNow
}));

// El registro y heartbeat permanecen públicos: Unity necesita registrarse antes
// de abrir el WebSocket, que sí queda protegido mediante PublisherKey.
app.MapPost("/api/devices/register",
    (RegisterDeviceRequest request, HttpContext context, DeviceRegistry registry, IConfiguration configuration) =>
    {
        if (!IsValidPublisherKey(context, configuration)) return Results.Unauthorized();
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
    (Guid id, HttpContext context, DeviceRegistry registry, IConfiguration configuration) =>
    {
        if (!IsValidPublisherKey(context, configuration)) return Results.Unauthorized();
        var ip = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "Unknown";
        return registry.Heartbeat(id, ip)
            ? Results.Ok(new { Status = "Online" })
            : Results.NotFound(new { Error = "Device not registered" });
    });

app.MapGet("/api/devices", (DeviceRegistry registry) => Results.Ok(registry.GetAll()))
    .RequireAuthorization();

app.MapGet("/api/profile/metrics", (DeviceRegistry registry, SignalingBroker broker) =>
{
    var snapshot = broker.GetProfileSnapshot();
    return Results.Ok(new
    {
        generatedAtUtc = DateTimeOffset.UtcNow,
        devices = registry.GetAll(),
        publishers = snapshot.publishers,
        viewers = snapshot.viewers,
        metricsHistory = snapshot.metricsHistory,
        events = snapshot.events
    });
}).RequireAuthorization("Administrator");

app.MapGet("/profile", () => Results.Redirect("/profile/index.html"));

app.MapGet("/transmission/{deviceId:guid}",
    (Guid deviceId, DeviceRegistry registry, HttpContext context) =>
    {
        if (!registry.GetAll().Any(device => device.Id == deviceId))
            return Results.NotFound(new { Error = "Cliente no registrado.", deviceId });

        var role = context.User.IsInRole("Administrator") ? "Administrator" : "Viewer";
        return Results.Redirect("/viewer/?deviceId=" +
            Uri.EscapeDataString(deviceId.ToString()) +
            "&role=" + Uri.EscapeDataString(role));
    }).RequireAuthorization();

app.MapDelete("/api/devices/{id:guid}", (Guid id, DeviceRegistry registry) =>
    registry.Remove(id) ? Results.NoContent() : Results.NotFound())
    .RequireAuthorization("Administrator");

// ── WebSocket: Publisher por clave privada; viewers por cookie de sesión ──
app.MapGet("/ws/signaling", async (
    HttpContext context,
    DeviceRegistry registry,
    SignalingBroker broker) =>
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

    var isAdministrator = false;
    if (role == "publisher")
    {
        if (!IsValidPublisherKey(context, app.Configuration))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("Invalid publisher key.");
            return;
        }
    }
    else
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("Authentication required.");
            return;
        }

        isAdministrator = context.User.IsInRole("Administrator");
    }

    if (!registry.GetAll().Any(device => device.Id == deviceId))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("Device is not registered.");
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await broker.HandleClientAsync(deviceId, role, socket, context.RequestAborted, isAdministrator);
});

app.MapControllers();
app.Run();


static bool IsValidPublisherKey(HttpContext context, IConfiguration configuration)
{
    var expected = configuration["Security:PublisherKey"] ?? string.Empty;
    var supplied = context.Request.Headers["X-UnityStream-Publisher-Key"].ToString();
    var expectedBytes = System.Text.Encoding.UTF8.GetBytes(expected);
    var suppliedBytes = System.Text.Encoding.UTF8.GetBytes(supplied);
    return !string.IsNullOrWhiteSpace(expected) && expectedBytes.Length == suppliedBytes.Length &&
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
}
