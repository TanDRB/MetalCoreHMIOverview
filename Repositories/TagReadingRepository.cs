using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Repositories
{
    public class TagReadingRepository : ITagReadingRepository
    {
        private readonly AppDbContext _db;
        public TagReadingRepository(AppDbContext db) => _db = db;

        public async Task AddReadingsAsync(IEnumerable<TagReading> readings, CancellationToken ct = default)
        {
            _db.TagReadings.AddRange(readings);
            await _db.SaveChangesAsync(ct);
            _db.ChangeTracker.Clear();
        }

        public Task<List<TagReading>> GetHistoryAsync(int tagId, DateTime fromUtc, DateTime toUtc, int take, CancellationToken ct = default) =>
            _db.TagReadings.AsNoTracking()
                .Where(r => r.TagDefinitionId == tagId && r.TimestampUtc >= fromUtc && r.TimestampUtc <= toUtc)
                .OrderByDescending(r => r.TimestampUtc)
                .Take(take)
                .ToListAsync(ct);

        public Task<List<TagReading>> GetLatestReadingPerTagAsync(CancellationToken ct = default) =>
            _db.TagReadings.AsNoTracking()
                .GroupBy(r => r.TagDefinitionId)
                .Select(g => g.OrderByDescending(x => x.TimestampUtc).First())
                .ToListAsync(ct);

        public async Task<int> DeleteOlderThanAsync(DateTime cutoffUtc, CancellationToken ct = default)
        {
            var tagIds = await _db.TagDefinitions.AsNoTracking().Select(t => t.Id).ToListAsync(ct);
            var deleted = 0;
            foreach (var tagId in tagIds)
                deleted += await _db.TagReadings.Where(r => r.TagDefinitionId == tagId && r.TimestampUtc < cutoffUtc).ExecuteDeleteAsync(ct);
            return deleted;
        }
    }
}
