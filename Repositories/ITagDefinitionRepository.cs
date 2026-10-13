using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Repositories
{
    public interface ITagDefinitionRepository
    {
        Task<List<TagDefinition>> GetEnabledTagsAsync(CancellationToken ct = default);
    }
}
