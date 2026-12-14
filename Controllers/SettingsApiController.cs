using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Controllers
{
    [ApiController]
    [Route("api/settings")]
    [Authorize]
    public class SettingsApiController : ControllerBase
    {
        private readonly ISettingsService _settings;
        private readonly ILogger<SettingsApiController> _logger;

        public SettingsApiController(ISettingsService settings, ILogger<SettingsApiController> logger)
        {
            _settings = settings;
            _logger = logger;
        }

        [HttpGet("connections")]
        public async Task<ActionResult> Connections(CancellationToken ct) => Ok(await _settings.GetConnectionsAsync(ct));

        [HttpPost("connections")]
        public Task<ActionResult> CreateConnection(ConnectionInput input, CancellationToken ct) =>
            Run(async () => await _settings.CreateConnectionAsync(input, ct));

        [HttpPut("connections/{id:int}")]
        public Task<ActionResult> UpdateConnection(int id, ConnectionInput input, CancellationToken ct) =>
            Run(async () => await _settings.UpdateConnectionAsync(id, input, ct));

        [HttpDelete("connections/{id:int}")]
        public Task<ActionResult> DeleteConnection(int id, CancellationToken ct) =>
            Run(async () =>
            {
                await _settings.DeleteConnectionAsync(id, ct);
                return new { ok = true };
            });

        [HttpGet("machines")]
        public async Task<ActionResult> Machines(CancellationToken ct) => Ok(await _settings.GetMachinesAsync(ct));

        [HttpPost("machines")]
        public Task<ActionResult> CreateMachine(MachineInput input, CancellationToken ct) =>
            Run(async () => await _settings.CreateMachineAsync(input, ct));

        [HttpPut("machines/{machineNo:int}")]
        public Task<ActionResult> UpdateMachine(int machineNo, MachineInput input, CancellationToken ct) =>
            Run(async () => await _settings.UpdateMachineAsync(machineNo, input, ct));

        [HttpDelete("machines/{machineNo:int}")]
        public Task<ActionResult> DeleteMachine(int machineNo, CancellationToken ct) =>
            Run(async () =>
            {
                await _settings.DeleteMachineAsync(machineNo, ct);
                return new { ok = true };
            });

        [HttpGet("machines/{machineNo:int}/tags")]
        public async Task<ActionResult> MachineTags(int machineNo, CancellationToken ct) => Ok(await _settings.GetMachineTagsAsync(machineNo, ct));

        [HttpPut("tags/{tagId:int}")]
        public Task<ActionResult> UpdateTag(int tagId, TagConfigInput input, CancellationToken ct) =>
            Run(async () => await _settings.UpdateTagAsync(tagId, input, ct));

        [HttpGet("limits")]
        public async Task<ActionResult> Limits(CancellationToken ct) => Ok(await _settings.GetLimitsAsync(ct));

        [HttpPut("limits/{machineNo:int}")]
        public Task<ActionResult> UpdateLimits(int machineNo, LimitsInput input, CancellationToken ct) =>
            Run(async () => await _settings.UpdateLimitsAsync(machineNo, input, ct));

        [HttpGet("templates")]
        public async Task<ActionResult> Templates(CancellationToken ct) => Ok(await _settings.GetTemplatesAsync(ct));

        [HttpPut("templates")]
        public Task<ActionResult> UpdateTemplates(Dictionary<string, string> templates, CancellationToken ct) =>
            Run(async () => await _settings.UpdateTemplatesAsync(templates, ct));

        private async Task<ActionResult> Run(Func<Task<object>> action)
        {
            try
            {
                return Ok(await action());
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Không lưu được cài đặt vào database");
                return BadRequest(new { error = "Không lưu được vào database, dữ liệu có thể bị trùng hoặc đã thay đổi. Hãy tải lại trang rồi thử lại." });
            }
        }
    }
}
