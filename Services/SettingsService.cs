using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Repositories;

namespace MetalCoreHMIOverview.Services
{
    public interface ISettingsService
    {
        Task<IReadOnlyList<ConnectionDto>> GetConnectionsAsync(CancellationToken ct = default);
        Task<ConnectionDto> CreateConnectionAsync(ConnectionInput input, CancellationToken ct = default);
        Task<ConnectionDto> UpdateConnectionAsync(int id, ConnectionInput input, CancellationToken ct = default);
        Task DeleteConnectionAsync(int id, CancellationToken ct = default);
        Task<IReadOnlyList<MachineDto>> GetMachinesAsync(CancellationToken ct = default);
        Task<MachineDto> CreateMachineAsync(MachineInput input, CancellationToken ct = default);
        Task<MachineDto> UpdateMachineAsync(int machineNo, MachineInput input, CancellationToken ct = default);
        Task DeleteMachineAsync(int machineNo, CancellationToken ct = default);
        Task<IReadOnlyList<TagConfigDto>> GetMachineTagsAsync(int machineNo, CancellationToken ct = default);
        Task<TagConfigDto> UpdateTagAsync(int tagId, TagConfigInput input, CancellationToken ct = default);
        Task<IReadOnlyList<LimitsDto>> GetLimitsAsync(CancellationToken ct = default);
        Task<LimitsDto> UpdateLimitsAsync(int machineNo, LimitsInput input, CancellationToken ct = default);
        Task<IReadOnlyDictionary<string, string>> GetTemplatesAsync(CancellationToken ct = default);
        Task<IReadOnlyDictionary<string, string>> UpdateTemplatesAsync(IReadOnlyDictionary<string, string> templates, CancellationToken ct = default);
    }

    public class SettingsService : ISettingsService
    {
        private const int MaxMachineNo = 999;
        private const int MaxPatternLength = 250;

        private readonly ISettingsRepository _repository;
        private readonly IOpcUaClientPool _clientPool;
        private readonly ITagReloadSignal _reloadSignal;
        private readonly IMachineCatalog _machineCatalog;

        public SettingsService(ISettingsRepository repository, IOpcUaClientPool clientPool, ITagReloadSignal reloadSignal, IMachineCatalog machineCatalog)
        {
            _repository = repository;
            _clientPool = clientPool;
            _reloadSignal = reloadSignal;
            _machineCatalog = machineCatalog;
        }

        public async Task<IReadOnlyList<ConnectionDto>> GetConnectionsAsync(CancellationToken ct = default) =>
            (await _repository.GetConnectionsAsync(ct)).Select(ToDto).ToList();

        public async Task<ConnectionDto> CreateConnectionAsync(ConnectionInput input, CancellationToken ct = default)
        {
            ValidateConnection(input);
            var connection = new KepwareConnection
            {
                Name = input.Name.Trim(),
                EndpointUrl = input.EndpointUrl.Trim(),
                Username = NullIfEmpty(input.Username),
                Password = NullIfEmpty(input.Username) == null ? null : NullIfEmpty(input.Password),
                IsEnabled = input.IsEnabled
            };
            await _repository.AddConnectionAsync(connection, ct);
            await ApplyChangesAsync(ct);
            return ToDto(connection);
        }

        public async Task<ConnectionDto> UpdateConnectionAsync(int id, ConnectionInput input, CancellationToken ct = default)
        {
            ValidateConnection(input);
            var connection = await _repository.GetConnectionAsync(id, ct) ?? throw new SettingsException("Không tìm thấy kết nối.");
            connection.Name = input.Name.Trim();
            connection.EndpointUrl = input.EndpointUrl.Trim();
            connection.Username = NullIfEmpty(input.Username);
            if (connection.Username == null) connection.Password = null;
            else if (!string.IsNullOrEmpty(input.Password)) connection.Password = input.Password;
            connection.IsEnabled = input.IsEnabled;
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
            return ToDto(connection);
        }

        public async Task DeleteConnectionAsync(int id, CancellationToken ct = default)
        {
            var connection = await _repository.GetConnectionAsync(id, ct) ?? throw new SettingsException("Không tìm thấy kết nối.");
            if (await _repository.ConnectionInUseAsync(id, ct)) throw new SettingsException("Còn máy đang dùng kết nối này, hãy chuyển các máy sang kết nối khác trước khi xóa.");
            _repository.RemoveConnection(connection);
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
        }

        public async Task<IReadOnlyList<MachineDto>> GetMachinesAsync(CancellationToken ct = default) =>
            (await _repository.GetMachinesAsync(ct)).Select(ToDto).ToList();

        public async Task<MachineDto> CreateMachineAsync(MachineInput input, CancellationToken ct = default)
        {
            ValidateMachineName(input.Name);
            var machineNo = input.MachineNo ?? await _repository.NextMachineNoAsync(ct);
            if (machineNo < 1 || machineNo > MaxMachineNo) throw new SettingsException($"Số máy phải từ 1 đến {MaxMachineNo}.");
            if (await _repository.GetMachineAsync(machineNo, ct) != null) throw new SettingsException($"Máy số {machineNo} đã tồn tại.");
            await RequireConnectionAsync(input.ConnectionId, ct);
            var machine = new Machine
            {
                MachineNo = machineNo,
                Name = string.IsNullOrWhiteSpace(input.Name) ? DbSeeder.DefaultMachineName(machineNo) : input.Name.Trim(),
                ConnectionId = input.ConnectionId,
                IsEnabled = input.IsEnabled
            };
            var templates = await LoadTemplatesAsync(ct);
            await _repository.AddMachineAsync(machine, ct);
            await _repository.AddTagsAsync(TagFactory.CreateForMachine(machineNo, input.ConnectionId, templates), ct);
            await ApplyChangesAsync(ct);
            return ToDto(machine);
        }

        public async Task<MachineDto> UpdateMachineAsync(int machineNo, MachineInput input, CancellationToken ct = default)
        {
            ValidateMachineName(input.Name);
            var machine = await _repository.GetMachineAsync(machineNo, ct) ?? throw new SettingsException("Không tìm thấy máy.");
            await RequireConnectionAsync(input.ConnectionId, ct);
            machine.Name = string.IsNullOrWhiteSpace(input.Name) ? DbSeeder.DefaultMachineName(machineNo) : input.Name.Trim();
            machine.IsEnabled = input.IsEnabled;
            if (machine.ConnectionId != input.ConnectionId)
            {
                machine.ConnectionId = input.ConnectionId;
                foreach (var tag in await _repository.GetTagsAsync(machineNo, ct)) tag.ConnectionId = input.ConnectionId;
            }
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
            return ToDto(machine);
        }

        public async Task DeleteMachineAsync(int machineNo, CancellationToken ct = default)
        {
            var machine = await _repository.GetMachineAsync(machineNo, ct) ?? throw new SettingsException("Không tìm thấy máy.");
            await _repository.RemoveMachineWithTagsAsync(machine, ct);
            await ApplyChangesAsync(ct);
        }

        public async Task<IReadOnlyList<TagConfigDto>> GetMachineTagsAsync(int machineNo, CancellationToken ct = default) =>
            (await _repository.GetTagsAsync(machineNo, ct)).Select(ToDto).ToList();

        public async Task<TagConfigDto> UpdateTagAsync(int tagId, TagConfigInput input, CancellationToken ct = default)
        {
            var nodeId = input.NodeId?.Trim() ?? string.Empty;
            if (!nodeId.StartsWith("ns=", StringComparison.OrdinalIgnoreCase) || nodeId.Length > 300) throw new SettingsException("NodeId phải bắt đầu bằng ns= (ví dụ ns=2;s=Channel.Device.Tag).");
            if (input.Scale <= 0) throw new SettingsException("Hệ số nhân phải lớn hơn 0.");
            var tag = await _repository.GetTagAsync(tagId, ct) ?? throw new SettingsException("Không tìm thấy tag.");
            tag.NodeId = nodeId;
            tag.Scale = input.Scale;
            tag.IsEnabled = input.IsEnabled;
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
            return ToDto(tag);
        }

        public async Task<IReadOnlyList<LimitsDto>> GetLimitsAsync(CancellationToken ct = default)
        {
            var machines = await _repository.GetMachinesAsync(ct);
            var tags = await _repository.GetTagsAsync(null, ct);
            return machines.Select(m => ToLimits(m, tags.Where(t => t.MachineNo == m.MachineNo).ToList())).ToList();
        }

        public async Task<LimitsDto> UpdateLimitsAsync(int machineNo, LimitsInput input, CancellationToken ct = default)
        {
            if (input.TemperatureStandard < 0 || input.TemperatureTolerance < 0 || input.Stage1Tolerance < 0 || input.Stage2Tolerance < 0)
                throw new SettingsException("Tiêu chuẩn và dung sai không được âm.");
            var machine = await _repository.GetMachineAsync(machineNo, ct) ?? throw new SettingsException("Không tìm thấy máy.");
            var tags = await _repository.GetTagsAsync(machineNo, ct);
            var temperature = tags.FirstOrDefault(t => t.Section == TagFactory.TemperatureSection && t.Metric == TagMetric.Actual);
            if (temperature != null)
            {
                temperature.Standard = input.TemperatureStandard;
                temperature.Tolerance = input.TemperatureTolerance;
            }
            foreach (var tag in tags.Where(t => t.Metric == TagMetric.Actual && TagFactory.StageOf(t) != null))
            {
                tag.Tolerance = TagFactory.StageOf(tag) == 1 ? input.Stage1Tolerance : input.Stage2Tolerance;
            }
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
            return ToLimits(machine, tags);
        }

        public async Task<IReadOnlyDictionary<string, string>> GetTemplatesAsync(CancellationToken ct = default) =>
            await LoadTemplatesAsync(ct);

        public async Task<IReadOnlyDictionary<string, string>> UpdateTemplatesAsync(IReadOnlyDictionary<string, string> templates, CancellationToken ct = default)
        {
            var cleaned = new Dictionary<string, string>();
            foreach (var key in TagTemplateKeys.All)
            {
                if (!templates.TryGetValue(key, out var pattern) || string.IsNullOrWhiteSpace(pattern)) throw new SettingsException($"Thiếu mẫu NodeId cho {key}.");
                pattern = pattern.Trim();
                if (!pattern.StartsWith("ns=", StringComparison.OrdinalIgnoreCase)) throw new SettingsException($"Mẫu NodeId của {key} phải bắt đầu bằng ns=.");
                if (pattern.Length > MaxPatternLength) throw new SettingsException($"Mẫu NodeId của {key} quá dài (tối đa {MaxPatternLength} ký tự).");
                if (!pattern.Contains("{N}")) throw new SettingsException($"Mẫu NodeId của {key} phải có {{N}} (số máy).");
                var needsStage = key is TagTemplateKeys.Pressure or TagTemplateKeys.ViscosityActual or TagTemplateKeys.ViscosityStandard;
                if (needsStage && !pattern.Contains("{S}")) throw new SettingsException($"Mẫu NodeId của {key} phải có {{S}} (công đoạn).");
                cleaned[key] = pattern;
            }
            await _repository.SetTemplatesAsync(cleaned, ct);
            foreach (var tag in await _repository.GetTagsAsync(null, ct))
            {
                var key = TagFactory.TemplateKeyOf(tag);
                if (key != null) tag.NodeId = TagFactory.BuildNodeId(cleaned[key], tag.MachineNo, TagFactory.StageOf(tag));
            }
            await _repository.SaveAsync(ct);
            await ApplyChangesAsync(ct);
            return cleaned;
        }

        private async Task<Dictionary<string, string>> LoadTemplatesAsync(CancellationToken ct)
        {
            var templates = await _repository.GetTemplatesAsync(ct);
            foreach (var key in TagTemplateKeys.All)
            {
                if (!templates.ContainsKey(key)) templates[key] = TagFactory.DefaultTemplates[key];
            }
            return templates;
        }

        private async Task RequireConnectionAsync(int connectionId, CancellationToken ct)
        {
            if (await _repository.GetConnectionAsync(connectionId, ct) == null) throw new SettingsException("Hãy chọn kết nối Kepware hợp lệ.");
        }

        private async Task ApplyChangesAsync(CancellationToken ct)
        {
            _reloadSignal.Request();
            await _machineCatalog.RefreshAsync(ct);
        }

        private static void ValidateMachineName(string? name)
        {
            if (name?.Trim().Length > 100) throw new SettingsException("Tên máy quá dài (tối đa 100 ký tự).");
        }

        private static void ValidateConnection(ConnectionInput input)
        {
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 100) throw new SettingsException("Tên kết nối không hợp lệ.");
            if (input.Username?.Trim().Length > 100) throw new SettingsException("Tên đăng nhập Kepware quá dài (tối đa 100 ký tự).");
            if (input.Password?.Length > 200) throw new SettingsException("Mật khẩu Kepware quá dài (tối đa 200 ký tự).");
            var endpoint = input.EndpointUrl?.Trim() ?? string.Empty;
            if (!endpoint.StartsWith("opc.tcp://", StringComparison.OrdinalIgnoreCase) || endpoint.Length > 300)
                throw new SettingsException("Địa chỉ Kepware phải có dạng opc.tcp://địa-chỉ:cổng.");
        }

        private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private ConnectionDto ToDto(KepwareConnection c)
        {
            var client = _clientPool.Find(c.Id);
            return new ConnectionDto(c.Id, c.Name, c.EndpointUrl, c.Username, !string.IsNullOrEmpty(c.Password), c.IsEnabled, client?.IsConnected ?? false, client?.LastError);
        }

        private static TagConfigDto ToDto(TagDefinition t) => new(t.Id, t.Name, t.Section, t.Metric.ToString(), t.Unit, t.NodeId, t.Scale, t.IsEnabled);

        private static MachineDto ToDto(Machine m) => new(m.MachineNo, m.Name, m.ConnectionId, m.IsEnabled);

        private static LimitsDto ToLimits(Machine machine, List<TagDefinition> tags)
        {
            var temperature = tags.FirstOrDefault(t => t.Section == TagFactory.TemperatureSection && t.Metric == TagMetric.Actual);
            double? ToleranceOf(int stage) => tags.FirstOrDefault(t => t.Metric == TagMetric.Actual && TagFactory.StageOf(t) == stage)?.Tolerance;
            return new LimitsDto(machine.MachineNo, machine.Name, temperature?.Standard, temperature?.Tolerance, ToleranceOf(1), ToleranceOf(2));
        }
    }
}
