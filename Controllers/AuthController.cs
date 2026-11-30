using System.Collections.Concurrent;
using System.Security.Claims;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private const int MaxFailures = 5;
        private const int LockSeconds = 60;
        private const int FailureDelayMs = 600;

        private static readonly ConcurrentDictionary<string, (int Failures, DateTime LockedUntilUtc)> Attempts = new();

        private readonly SettingsOptions _options;

        public AuthController(IOptions<SettingsOptions> options) => _options = options.Value;

        [HttpGet("me")]
        public ActionResult Me() => Ok(new { authenticated = User.Identity?.IsAuthenticated == true, username = User.Identity?.Name });

        [HttpPost("login")]
        public async Task<ActionResult> Login(LoginInput input)
        {
            var client = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (Attempts.TryGetValue(client, out var state) && state.LockedUntilUtc > DateTime.UtcNow)
                return StatusCode(StatusCodes.Status429TooManyRequests, new { error = $"Nhập sai quá nhiều lần, hãy thử lại sau {LockSeconds} giây." });
            var passwordOk = PasswordHasher.Verify(input.Password ?? string.Empty, _options.PasswordHash);
            var userOk = string.Equals(input.Username?.Trim(), _options.Username, StringComparison.OrdinalIgnoreCase);
            if (!passwordOk || !userOk)
            {
                var failures = (Attempts.TryGetValue(client, out var previous) ? previous.Failures : 0) + 1;
                Attempts[client] = failures >= MaxFailures ? (0, DateTime.UtcNow.AddSeconds(LockSeconds)) : (failures, DateTime.MinValue);
                await Task.Delay(FailureDelayMs);
                return Unauthorized(new { error = "Sai tài khoản hoặc mật khẩu." });
            }
            Attempts.TryRemove(client, out _);
            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, _options.Username) }, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Ok(new { authenticated = true, username = _options.Username });
        }

        [HttpPost("logout")]
        public async Task<ActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Ok(new { authenticated = false });
        }
    }
}
