using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models;
using MetalCoreHMIOverview.Repositories;

namespace MetalCoreHMIOverview.Services
{
    public record MachineInfo(int MachineNo, string Name);

    public interface IMachineCatalog
    {
        IReadOnlyList<MachineInfo> Current { get; }
        bool Contains(int machineNo);
        string NameOf(int machineNo);
        Task RefreshAsync(CancellationToken ct = default);
    }

    public sealed class MachineCatalog : IMachineCatalog
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<MachineCatalog> _logger;
        private volatile IReadOnlyList<MachineInfo> _current;

        public MachineCatalog(IServiceScopeFactory scopeFactory, ILogger<MachineCatalog> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _current = Enumerable.Range(1, MachineConfig.DefaultCount)
                .Select(no => new MachineInfo(no, DbSeeder.DefaultMachineName(no)))
                .ToList();
        }

        public IReadOnlyList<MachineInfo> Current => _current;

        public bool Contains(int machineNo) => _current.Any(m => m.MachineNo == machineNo);

        public string NameOf(int machineNo) =>
            _current.FirstOrDefault(m => m.MachineNo == machineNo)?.Name ?? DbSeeder.DefaultMachineName(machineNo);

        public async Task RefreshAsync(CancellationToken ct = default)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var machines = await scope.ServiceProvider.GetRequiredService<ISettingsRepository>().GetMachinesAsync(ct);
                var enabled = machines.Where(m => m.IsEnabled).Select(m => new MachineInfo(m.MachineNo, m.Name)).ToList();
                if (machines.Count > 0) _current = enabled;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("Không đọc được danh sách máy: {Message}", ex.Message);
            }
        }
    }
}
