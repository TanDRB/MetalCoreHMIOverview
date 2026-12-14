using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Repositories
{
    public record ActiveConfiguration(List<KepwareConnection> Connections, List<Machine> Machines, List<TagDefinition> Tags, bool IsFallback = false);

    public interface ISettingsRepository
    {
        Task<ActiveConfiguration> GetActiveConfigurationAsync(CancellationToken ct = default);
        Task<List<KepwareConnection>> GetConnectionsAsync(CancellationToken ct = default);
        Task<KepwareConnection?> GetConnectionAsync(int id, CancellationToken ct = default);
        Task AddConnectionAsync(KepwareConnection connection, CancellationToken ct = default);
        void RemoveConnection(KepwareConnection connection);
        Task<bool> ConnectionInUseAsync(int connectionId, CancellationToken ct = default);
        Task<List<Machine>> GetMachinesAsync(CancellationToken ct = default);
        Task<Machine?> GetMachineAsync(int machineNo, CancellationToken ct = default);
        Task AddMachineAsync(Machine machine, CancellationToken ct = default);
        Task RemoveMachineWithTagsAsync(Machine machine, CancellationToken ct = default);
        Task<int> NextMachineNoAsync(CancellationToken ct = default);
        Task<Dictionary<string, string>> GetTemplatesAsync(CancellationToken ct = default);
        Task SetTemplatesAsync(IReadOnlyDictionary<string, string> templates, CancellationToken ct = default);
        Task<List<TagDefinition>> GetTagsAsync(int? machineNo = null, CancellationToken ct = default);
        Task<TagDefinition?> GetTagAsync(int id, CancellationToken ct = default);
        Task AddTagsAsync(IEnumerable<TagDefinition> tags, CancellationToken ct = default);
        Task SaveAsync(CancellationToken ct = default);
    }
}
