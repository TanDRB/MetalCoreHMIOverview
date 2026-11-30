using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Services
{
    public class TagService : ITagService
    {
        private readonly ITagCache _cache;
        private readonly IOpcUaClientPool _clientPool;

        public TagService(ITagCache cache, IOpcUaClientPool clientPool)
        {
            _cache = cache;
            _clientPool = clientPool;
        }

        public IReadOnlyList<TagValueDto> GetLatest(int? machineNo = null, string? section = null)
        {
            var all = _cache.GetAll();
            var plcStandardBySection = all
                .Where(v => v.Metric == TagMetric.Standard && v.Value > 0)
                .ToDictionary(v => (v.MachineNo, v.Section), v => v.Value);
            IEnumerable<TagValueDto> values = all.Select(v =>
                v.Metric == TagMetric.Actual && plcStandardBySection.TryGetValue((v.MachineNo, v.Section), out var standard)
                    ? v with { Standard = standard }
                    : v);
            if (machineNo.HasValue) values = values.Where(v => v.MachineNo == machineNo.Value);
            if (!string.IsNullOrWhiteSpace(section)) values = values.Where(v => v.Section.Equals(section, StringComparison.OrdinalIgnoreCase));
            return values.ToList();
        }

        public OpcStatusDto GetStatus()
        {
            var clients = _clientPool.Clients;
            return new OpcStatusDto
            {
                IsConnected = clients.Count > 0 && clients.All(c => c.IsConnected),
                Endpoint = string.Join(", ", clients.Select(c => c.EndpointUrl)),
                LastReadUtc = _cache.LastReadUtc,
                LastError = clients.Select(c => c.LastError).FirstOrDefault(e => e != null),
                TagCount = _cache.TagCount,
                Connections = clients.Select(c => new OpcConnectionStatusDto(c.ConnectionId, c.Name, c.IsConnected, c.LastError)).ToList()
            };
        }
    }
}
