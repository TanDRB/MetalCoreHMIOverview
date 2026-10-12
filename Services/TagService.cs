using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Repositories;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Services
{
    public class TagService : ITagService
    {
        private readonly ITagCache _cache;
        private readonly IOpcUaClient _opcClient;
        private readonly ITagReadingRepository _readings;
        private readonly OpcUaOptions _options;

        public TagService(ITagCache cache, IOpcUaClient opcClient, ITagReadingRepository readings, IOptions<OpcUaOptions> options)
        {
            _cache = cache;
            _opcClient = opcClient;
            _readings = readings;
            _options = options.Value;
        }

        public IReadOnlyList<TagValueDto> GetLatest(int? machineNo = null, string? section = null)
        {
            var all = _cache.GetAll();
            var plcStandardBySection = all
                .Where(v => v.Metric == TagMetric.Standard && v.Value.HasValue)
                .ToDictionary(v => (v.MachineNo, v.Section), v => v.Value);
            IEnumerable<TagValueDto> values = all.Select(v =>
                v.Metric == TagMetric.Actual && plcStandardBySection.TryGetValue((v.MachineNo, v.Section), out var standard)
                    ? v with { Standard = standard }
                    : v);
            if (machineNo.HasValue) values = values.Where(v => v.MachineNo == machineNo.Value);
            if (!string.IsNullOrWhiteSpace(section)) values = values.Where(v => v.Section.Equals(section, StringComparison.OrdinalIgnoreCase));
            return values.ToList();
        }

        public async Task<IReadOnlyList<TagReadingDto>> GetHistoryAsync(int tagId, DateTime? fromUtc, DateTime? toUtc, int take, CancellationToken ct = default)
        {
            var to = toUtc ?? DateTime.UtcNow;
            var from = fromUtc ?? to.AddHours(-1);
            take = Math.Clamp(take, 1, 5000);
            var readings = await _readings.GetHistoryAsync(tagId, from, to, take, ct);
            return readings.Select(r => new TagReadingDto { TimestampUtc = r.TimestampUtc, Value = r.Value, IsGood = r.IsGood }).ToList();
        }

        public Task<IReadOnlyList<OpcNodeDto>> BrowseAsync(string? nodeId, CancellationToken ct = default) =>
            _opcClient.BrowseAsync(nodeId, ct);

        public OpcStatusDto GetStatus() => new()
        {
            IsConnected = _opcClient.IsConnected,
            Endpoint = _options.EndpointUrl,
            LastReadUtc = _cache.LastReadUtc,
            LastError = _opcClient.LastError,
            TagCount = _cache.TagCount
        };
    }
}
