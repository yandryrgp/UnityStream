using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace UnityStream.Server.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IConfiguration configuration) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
            return Unauthorized(new { error = "Usuario o contraseña incorrectos." });

        var user = configuration.GetSection("Authentication:Users").GetChildren()
            .FirstOrDefault(item => string.Equals(item["Username"], request.Username.Trim(), StringComparison.OrdinalIgnoreCase));

        var expectedPassword = user?["Password"] ?? string.Empty;
        var suppliedBytes = Encoding.UTF8.GetBytes(request.Password);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedPassword);
        var validPassword = expectedBytes.Length > 0 && expectedBytes.Length == suppliedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
        var role = user?["Role"];

        if (!validPassword || role is not ("Administrator" or "Viewer"))
            return Unauthorized(new { error = "Usuario o contraseña incorrectos." });

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, user!["Username"]!),
            new Claim(ClaimTypes.Role, role!),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity), new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            });

        return Ok(new { username = user["Username"], role });
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me() => Ok(new
    {
        username = User.Identity?.Name,
        role = User.FindFirstValue(ClaimTypes.Role)
    });

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { success = true });
    }

    public sealed record LoginRequest(string Username, string Password);
}
