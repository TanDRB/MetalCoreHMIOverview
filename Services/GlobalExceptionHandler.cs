using Microsoft.AspNetCore.Diagnostics;

namespace MetalCoreHMIOverview.Services
{
    public sealed class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
        {
            var original = context.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? context.Request.Path.Value ?? string.Empty;
            _logger.LogError(
                exception,
                "SYSTEM ERROR | TraceId: {TraceId} | Method: {Method} | Path: {Path}{Query} | IP: {Ip} | User: {User}",
                context.TraceIdentifier,
                context.Request.Method,
                original,
                context.Request.QueryString,
                context.Connection.RemoteIpAddress,
                context.User.Identity?.Name ?? "anonymous");
            if (!original.StartsWith("/api", StringComparison.OrdinalIgnoreCase)) return false;
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(
                new { success = false, message = "Lỗi hệ thống", traceId = context.TraceIdentifier }, cancellationToken);
            return true;
        }
    }
}
