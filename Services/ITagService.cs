using MetalCoreHMIOverview.Models.Dtos;

namespace MetalCoreHMIOverview.Services
{
    public interface ITagService
    {
        IReadOnlyList<TagValueDto> GetLatest(int? machineNo = null, string? section = null);
        OpcStatusDto GetStatus();
    }
}
