using UnityStream.Server.Models;
using UnityStream.Server.Services;

// ── Configuración de servicios y arranque de la aplicación ───────────────
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddSingleton<AccessControlStore>();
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

// ── Comprobación de estado y registro de dispositivos ────────────────────

const string AuthCookieName = "UnityStream.Auth";
AccessControlStore.AuthenticatedUser? CurrentUser(HttpContext context, AccessControlStore store)
{
    var token = context.Request.Cookies[AuthCookieName];
    return store.TryAuthenticate(token ?? string.Empty, out var user) ? user : null;
}
bool SameOrigin(HttpContext context)
{
    if (!context.Request.Headers.TryGetValue("Origin", out var origin)) return true;
    return Uri.TryCreate(origin.ToString(), UriKind.Absolute, out var parsed) &&
           parsed.Authority.Equals(context.Request.Host.Value, StringComparison.OrdinalIgnoreCase) &&
           parsed.Scheme.Equals(context.Request.Scheme, StringComparison.OrdinalIgnoreCase);
}

app.MapGet("/api/auth/bootstrap/status", (AccessControlStore store) => Results.Ok(new { required = !store.HasUsers() }));
app.MapPost("/api/auth/bootstrap", (BootstrapRequest? request, HttpContext context, AccessControlStore store) =>
{
    if (!SameOrigin(context)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (request is null || string.IsNullOrWhiteSpace(request.Username) ||
        string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrEmpty(request.Password))
        return Results.BadRequest(new { error = "Completa usuario, nombre visible y contraseña." });
    try
    {
        var user = store.Bootstrap(request.Username.Trim(), request.DisplayName.Trim(), request.Password);
        var login = store.Login(request.Username.Trim(), request.Password);
        context.Response.Cookies.Append(AuthCookieName, login.Token, new CookieOptions
        {
            HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict,
            Path = "/", MaxAge = TimeSpan.FromHours(12), IsEssential = true
        });
        return Results.Ok(new { user });
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapPost("/api/auth/login", (LoginRequest? request, HttpContext context, AccessControlStore store) =>
{
    if (!SameOrigin(context)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (request is null || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
        return Results.BadRequest(new { error = "Escribe tu usuario y contraseña." });
    try
    {
        var login = store.Login(request.Username.Trim(), request.Password);
        context.Response.Cookies.Append(AuthCookieName, login.Token, new CookieOptions
        {
            HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict,
            Path = "/", MaxAge = TimeSpan.FromHours(12), IsEssential = true
        });
        return Results.Ok(new { user = login.User });
    }
    catch (UnauthorizedAccessException ex) { return Results.Unauthorized(); }
});
app.MapPost("/api/auth/logout", (HttpContext context, AccessControlStore store) =>
{
    if (!SameOrigin(context)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var token = context.Request.Cookies[AuthCookieName];
    if (!string.IsNullOrEmpty(token)) store.Logout(token);
    context.Response.Cookies.Delete(AuthCookieName, new CookieOptions { HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/" });
    return Results.NoContent();
});
app.MapGet("/api/auth/me", (HttpContext context, AccessControlStore store) =>
{
    var user = CurrentUser(context, store);
    return user is null ? Results.Unauthorized() : Results.Ok(new { userId=user.Id, username=user.Username, displayName=user.DisplayName });
});

app.MapPost("/api/sessions", (CreateSessionRequest request, HttpContext context, DeviceRegistry devices, AccessControlStore store) =>
{
    var user = CurrentUser(context, store);
    if (user is null) return Results.Unauthorized();
    if (!devices.GetAll().Any(d => d.Id == request.DeviceId)) return Results.NotFound(new { error = "El dispositivo no está registrado." });
    try { return Results.Ok(store.CreateSession(user.Id, request.DeviceId, request.Name)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (Microsoft.Data.Sqlite.SqliteException) { return Results.Conflict(new { error = "El dispositivo ya tiene una sesión registrada." }); }
});
app.MapGet("/api/sessions/by-device/{deviceId:guid}", (Guid deviceId, AccessControlStore store) =>
    store.GetSessionByDevice(deviceId) is { } session ? Results.Ok(session) : Results.NotFound());

app.MapGet("/api/sessions/by-device/{deviceId:guid}/access", (Guid deviceId, HttpContext context, AccessControlStore store) =>
{
    var user = CurrentUser(context, store); if (user is null) return Results.Unauthorized();
    var authorization = store.AuthorizeViewer(user.Id, deviceId);
    return authorization is null ? Results.StatusCode(StatusCodes.Status403Forbidden) : Results.Ok(new
    {
        authorization.SessionId, authorization.UserId, authorization.CanViewStream,
        authorization.CanViewCommandCatalog, authorization.Permissions,
        isOwner = authorization.Permissions.Contains("*")
    });
});
app.MapGet("/api/sessions/{sessionId}/users", (string sessionId, HttpContext context, AccessControlStore store) =>
{
    var user = CurrentUser(context, store); if (user is null) return Results.Unauthorized();
    try { return Results.Ok(store.Members(user.Id, sessionId)); }
    catch (UnauthorizedAccessException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
});
app.MapPost("/api/sessions/{sessionId}/users", async (string sessionId, GrantMemberRequest request, HttpContext context, AccessControlStore store, SignalingBroker broker) =>
{
    var user = CurrentUser(context, store); if (user is null) return Results.Unauthorized();
    if (!SameOrigin(context)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    try
    {
        var membership = store.Grant(user.Id, sessionId, request.Username, request.DisplayName, request.Password ?? string.Empty,
            request.CanViewStream, request.CanViewCommandCatalog, request.Permissions ?? [], request.ExpiresAtUtc);
        var targetUserId = store.GetUserIdByUsername(request.Username);
        var deviceId = store.GetDeviceIdForSession(sessionId);
        if (targetUserId is not null && deviceId != Guid.Empty)
            await broker.UpdateViewerAuthorizationAsync(deviceId, targetUserId, store.AuthorizeViewer(targetUserId, deviceId), context.RequestAborted);
        return Results.Ok(membership);
    }
    catch (UnauthorizedAccessException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (Microsoft.Data.Sqlite.SqliteException) { return Results.Conflict(new { error = "No se pudo guardar la asignación. Verifica el usuario y la sesión." }); }
});
app.MapDelete("/api/sessions/{sessionId}/users/{userId}", async (string sessionId, string userId, HttpContext context, AccessControlStore store, SignalingBroker broker) =>
{
    var user = CurrentUser(context, store); if (user is null) return Results.Unauthorized();
    if (!SameOrigin(context)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    try
    {
        store.Revoke(user.Id, sessionId, userId);
        var deviceId = store.GetDeviceIdForSession(sessionId);
        if (deviceId != Guid.Empty)
            await broker.UpdateViewerAuthorizationAsync(deviceId, userId, null, context.RequestAborted);
        return Results.NoContent();
    }
    catch (UnauthorizedAccessException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
});
app.MapGet("/api/sessions/{sessionId}/audit", (string sessionId, int? limit, HttpContext context, AccessControlStore store) =>
{
    var user = CurrentUser(context, store); if (user is null) return Results.Unauthorized();
    try { return Results.Ok(store.AuditEntries(user.Id, sessionId, limit ?? 100)); }
    catch (UnauthorizedAccessException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
});

app.MapGet("/", () => Results.Ok(new
{
    Application = "UnityStream.Server",
    Version = "0.12.0",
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

// ── Panel de supervisión y endpoints de perfiles ─────────────────────────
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
});

app.MapGet("/profile", () => Results.Redirect("/profile/index.html"));

// Abre directamente el visor de transmisión del cliente solicitado.
// ── Acceso al visor y administración de dispositivos ─────────────────────
app.MapGet("/transmission/{deviceId:guid}", (Guid deviceId, DeviceRegistry registry) =>
{
    if (!registry.GetAll().Any(device => device.Id == deviceId))
        return Results.NotFound(new { Error = "Cliente no registrado.", deviceId });

    return Results.Redirect("/viewer/?deviceId=" + Uri.EscapeDataString(deviceId.ToString()));
});

app.MapDelete("/api/devices/{id:guid}", (Guid id, DeviceRegistry registry) =>
    registry.Remove(id) ? Results.NoContent() : Results.NotFound());

// ── Endpoint de señalización mediante WebSocket ─────────────────────────
app.MapGet("/ws/signaling", async (
    HttpContext context,
    DeviceRegistry registry,
    SignalingBroker broker,
    AccessControlStore accessStore) =>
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

    if (!registry.GetAll().Any(device => device.Id == deviceId))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("Device is not registered.");
        return;
    }

    ViewerAuthorization? viewerAuthorization = null;
    if (role == "viewer")
    {
        var user = CurrentUser(context, accessStore);
        if (user is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        viewerAuthorization = accessStore.AuthorizeViewer(user.Id, deviceId);
        if (viewerAuthorization is null || !viewerAuthorization.CanViewStream)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await broker.HandleClientAsync(deviceId, role, socket, context.RequestAborted, viewerAuthorization);
});

app.Run();

public sealed record BootstrapRequest(string? Username, string? DisplayName, string? Password);
public sealed record LoginRequest(string? Username, string? Password);
public sealed record CreateSessionRequest(Guid DeviceId, string Name);
public sealed record GrantMemberRequest(string Username, string DisplayName, string? Password, bool CanViewStream, bool CanViewCommandCatalog, string[]? Permissions, DateTimeOffset? ExpiresAtUtc);
