using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Mvc;

namespace MetalCoreHMIOverview.Controllers
{
    [ApiController]
    [Route("api/tags")]
    public class TagsController : ControllerBase
    {
        private readonly ITagService _tags;

        public TagsController(ITagService tags) => _tags = tags;

        [HttpGet("latest")]
        public ActionResult<IReadOnlyList<TagValueDto>> Latest([FromQuery] int? machine, [FromQuery] string? section) =>
            Ok(_tags.GetLatest(machine, section));

        [HttpGet("status")]
        public ActionResult<OpcStatusDto> Status() => Ok(_tags.GetStatus());
    }
}
