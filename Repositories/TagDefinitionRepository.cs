using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Repositories
{
    public class TagDefinitionRepository : ITagDefinitionRepository
    {
        private readonly AppDbContext _db;

        public TagDefinitionRepository(AppDbContext db) => _db = db;

        public Task<List<TagDefinition>> GetEnabledTagsAsync(CancellationToken ct = default) =>
            _db.TagDefinitions.AsNoTracking().Where(t => t.IsEnabled).OrderBy(t => t.Id).ToListAsync(ct);
    }
}
