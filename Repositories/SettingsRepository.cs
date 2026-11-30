using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Repositories
{
    public class SettingsRepository : ISettingsRepository
    {
        private readonly AppDbContext _db;

        public SettingsRepository(AppDbContext db) => _db = db;

        public async Task<ActiveConfiguration> GetActiveConfigurationAsync(CancellationToken ct = default)
        {
            var connections = await _db.KepwareConnections.AsNoTracking().Where(c => c.IsEnabled).OrderBy(c => c.Id).ToListAsync(ct);
            var machines = await _db.Machines.AsNoTracking().Where(m => m.IsEnabled).OrderBy(m => m.MachineNo).ToListAsync(ct);
            var machineNos = machines.Select(m => m.MachineNo).ToHashSet();
            var connectionIds = connections.Select(c => c.Id).ToHashSet();
            var tags = (await _db.TagDefinitions.AsNoTracking().Where(t => t.IsEnabled).OrderBy(t => t.Id).ToListAsync(ct))
                .Where(t => machineNos.Contains(t.MachineNo) && connectionIds.Contains(t.ConnectionId))
                .ToList();
            return new ActiveConfiguration(connections, machines, tags);
        }

        public Task<List<KepwareConnection>> GetConnectionsAsync(CancellationToken ct = default) =>
            _db.KepwareConnections.AsNoTracking().OrderBy(c => c.Id).ToListAsync(ct);

        public Task<KepwareConnection?> GetConnectionAsync(int id, CancellationToken ct = default) =>
            _db.KepwareConnections.FirstOrDefaultAsync(c => c.Id == id, ct);

        public async Task AddConnectionAsync(KepwareConnection connection, CancellationToken ct = default)
        {
            _db.KepwareConnections.Add(connection);
            await _db.SaveChangesAsync(ct);
        }

        public void RemoveConnection(KepwareConnection connection) => _db.KepwareConnections.Remove(connection);

        public Task<bool> ConnectionInUseAsync(int connectionId, CancellationToken ct = default) =>
            _db.Machines.AnyAsync(m => m.ConnectionId == connectionId, ct);

        public Task<List<Machine>> GetMachinesAsync(CancellationToken ct = default) =>
            _db.Machines.AsNoTracking().OrderBy(m => m.MachineNo).ToListAsync(ct);

        public Task<Machine?> GetMachineAsync(int machineNo, CancellationToken ct = default) =>
            _db.Machines.FirstOrDefaultAsync(m => m.MachineNo == machineNo, ct);

        public async Task AddMachineAsync(Machine machine, CancellationToken ct = default)
        {
            _db.Machines.Add(machine);
            await _db.SaveChangesAsync(ct);
        }

        public async Task RemoveMachineWithTagsAsync(Machine machine, CancellationToken ct = default)
        {
            await _db.TagReadings.Where(r => _db.TagDefinitions.Any(t => t.Id == r.TagDefinitionId && t.MachineNo == machine.MachineNo)).ExecuteDeleteAsync(ct);
            await _db.TagDefinitions.Where(t => t.MachineNo == machine.MachineNo).ExecuteDeleteAsync(ct);
            _db.Machines.Remove(machine);
            await _db.SaveChangesAsync(ct);
        }

        public async Task<int> NextMachineNoAsync(CancellationToken ct = default) =>
            (await _db.Machines.Select(m => (int?)m.MachineNo).MaxAsync(ct) ?? 0) + 1;

        public async Task<Dictionary<string, string>> GetTemplatesAsync(CancellationToken ct = default) =>
            await _db.TagTemplates.AsNoTracking().ToDictionaryAsync(t => t.Key, t => t.NodeIdPattern, ct);

        public async Task SetTemplatesAsync(IReadOnlyDictionary<string, string> templates, CancellationToken ct = default)
        {
            var existing = await _db.TagTemplates.ToListAsync(ct);
            foreach (var template in templates)
            {
                var row = existing.FirstOrDefault(t => t.Key == template.Key);
                if (row == null) _db.TagTemplates.Add(new TagTemplate { Key = template.Key, NodeIdPattern = template.Value });
                else row.NodeIdPattern = template.Value;
            }
            await _db.SaveChangesAsync(ct);
        }

        public Task<List<TagDefinition>> GetTagsAsync(int? machineNo = null, CancellationToken ct = default) =>
            _db.TagDefinitions.Where(t => !machineNo.HasValue || t.MachineNo == machineNo.Value).OrderBy(t => t.Id).ToListAsync(ct);

        public Task<TagDefinition?> GetTagAsync(int id, CancellationToken ct = default) =>
            _db.TagDefinitions.FirstOrDefaultAsync(t => t.Id == id, ct);

        public async Task AddTagsAsync(IEnumerable<TagDefinition> tags, CancellationToken ct = default)
        {
            _db.TagDefinitions.AddRange(tags);
            await _db.SaveChangesAsync(ct);
        }

        public Task SaveAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
    }
}
