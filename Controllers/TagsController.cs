using System.Text.Json;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Controllers
{
    [ApiController]
    [Route("api/tags")]
    public class TagsController : ControllerBase
    {
        private static readonly JsonSerializerOptions StreamJson = new(JsonSerializerDefaults.Web);
        private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(3);
        private static readonly string ServerStartId = DateTime.UtcNow.Ticks.ToString();

        private readonly ITagService _tags;
        private readonly ITagCache _cache;
        private readonly int _uiRefreshMs;
        private readonly IWebHostEnvironment _env;

        public TagsController(ITagService tags, ITagCache cache, IOptions<OpcUaOptions> options, IWebHostEnvironment env)
        {
            _tags = tags;
            _cache = cache;
            _env = env;
            _uiRefreshMs = Math.Clamp(options.Value.UiRefreshMs, 100, 10000);
        }

        [HttpGet("stream")]     
        public async Task Stream(CancellationToken ct)
        {
            Response.Headers.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache";
            Response.Headers["X-Accel-Buffering"] = "no";
            var version = -1L;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    version = await _cache.WaitForChangeAsync(version, KeepAlive, ct);
                    var status = _tags.GetStatus();
                    var statusPayload = JsonSerializer.Serialize(
                        new { connected = status.IsConnected, version = ServerStartId }, StreamJson);
                    var payload = JsonSerializer.Serialize(_tags.GetLatest(), StreamJson);
                    await Response.WriteAsync($"event: status\ndata: {statusPayload}\n\ndata: {payload}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                    await Task.Delay(_uiRefreshMs, ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        [HttpGet("latest")]
        public ActionResult<IReadOnlyList<TagValueDto>> Latest([FromQuery] int? machine, [FromQuery] string? section) =>
            Ok(_tags.GetLatest(machine, section));

        [HttpGet("{tagId:int}/history")]
        public async Task<ActionResult<IReadOnlyList<TagReadingDto>>> History(
            int tagId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int take = 500, CancellationToken ct = default) =>
            Ok(await _tags.GetHistoryAsync(tagId, from?.ToUniversalTime(), to?.ToUniversalTime(), take, ct));

        [HttpGet("browse")]
        public async Task<ActionResult<IReadOnlyList<OpcNodeDto>>> Browse([FromQuery] string? nodeId, CancellationToken ct)
        {
            if (!_env.IsDevelopment()) return NotFound();
            return Ok(await _tags.BrowseAsync(nodeId, ct));
        }

        [HttpGet("status")]
        public ActionResult<OpcStatusDto> Status() => Ok(_tags.GetStatus());
    }
}
