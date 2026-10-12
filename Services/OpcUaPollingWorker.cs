using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Repositories;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Services
{
    public class OpcUaPollingWorker : BackgroundService
    {
        private const int MaxPendingReadings = 50_000;

        private readonly IServiceScopeFactory _scopes;
        private readonly IOpcUaClient _opc;
        private readonly ITagCache _cache;
        private readonly OpcUaOptions _opt;
        private readonly ILogger<OpcUaPollingWorker> _log;
        private readonly Dictionary<int, (double Value, DateTime At)> _lastSaved = new();

        public OpcUaPollingWorker(IServiceScopeFactory scopes, IOpcUaClient opc, ITagCache cache,
            IOptions<OpcUaOptions> options, ILogger<OpcUaPollingWorker> log)
        {
            _scopes = scopes;
            _opc = opc;
            _cache = cache;
            _opt = options.Value;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var tags = new List<TagDefinition>();
            var scales = new Dictionary<int, double>();
            var nextReload = DateTime.MinValue;
            var nextPersist = DateTime.UtcNow.AddSeconds(_opt.PersistIntervalSec);
            var nextCleanup = DateTime.UtcNow.AddMinutes(1);
            var pending = new List<TagReading>();
            var seeded = false;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (DateTime.UtcNow >= nextReload)
                    {
                        using var scope = _scopes.CreateScope();
                        tags = await LoadTagsAsync(scope, stoppingToken);
                        scales = tags.ToDictionary(t => t.Id, t => t.Scale);
                        _cache.Update(tags, tags.Select(t => new OpcReadResult(t.Id, null, false, DateTime.UtcNow)));
                        if (!seeded)
                        {
                            seeded = true;
                            await SeedLastKnownAsync(scope, tags, stoppingToken);
                        }
                        nextReload = DateTime.UtcNow.AddSeconds(_opt.ReloadTagsIntervalSec);
                    }
                    var raw = await _opc.ReadAsync(tags, stoppingToken);
                    var results = raw
                        .Select(r => r.Value.HasValue && scales.TryGetValue(r.TagId, out var k) && k != 1
                            ? r with { Value = Math.Round(r.Value.Value * k, 4) }
                            : r)
                        .ToList();
                    _cache.Update(tags, results);
                    CollectChangedReadings(results, pending);
                    if (DateTime.UtcNow >= nextPersist)
                    {
                        nextPersist = DateTime.UtcNow.AddSeconds(_opt.PersistIntervalSec);
                        await PersistAsync(pending, stoppingToken);
                    }
                    if (_opt.RetentionDays > 0 && DateTime.UtcNow >= nextCleanup)
                    {
                        nextCleanup = DateTime.UtcNow.AddHours(1);
                        using var scope = _scopes.CreateScope();
                        var repo = scope.ServiceProvider.GetRequiredService<ITagReadingRepository>();
                        var n = await repo.DeleteOlderThanAsync(DateTime.UtcNow.AddDays(-_opt.RetentionDays), stoppingToken);
                        if (n > 0) _log.LogInformation("Đã xóa {Count} bản ghi lịch sử cũ", n);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Lỗi vòng đọc dữ liệu");
                }
                try { await Task.Delay(_opt.PollIntervalMs, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        private void CollectChangedReadings(IEnumerable<OpcReadResult> results, List<TagReading> pending)
        {
            var heartbeat = TimeSpan.FromSeconds(_opt.HistoryHeartbeatSec);
            foreach (var r in results)
            {
                if (!r.Value.HasValue) continue;
                var changed = !_lastSaved.TryGetValue(r.TagId, out var last)
                    || last.Value != r.Value.Value
                    || r.TimestampUtc - last.At >= heartbeat;
                if (!changed) continue;
                _lastSaved[r.TagId] = (r.Value.Value, r.TimestampUtc);
                pending.Add(new TagReading
                {
                    TagDefinitionId = r.TagId,
                    Value = r.Value,
                    IsGood = r.IsGood,
                    TimestampUtc = r.TimestampUtc
                });
            }
        }

        private async Task<List<TagDefinition>> LoadTagsAsync(IServiceScope scope, CancellationToken ct)
        {
            try
            {
                var tags = await scope.ServiceProvider.GetRequiredService<ITagDefinitionRepository>().GetEnabledAsync(ct);
                if (tags.Count > 0) return tags;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning("Không đọc được danh sách tag từ database, dùng danh sách mặc định: {Message}", ex.Message);
            }
            return DbSeeder.DefaultTags();
        }

        private async Task SeedLastKnownAsync(IServiceScope scope, List<TagDefinition> tags, CancellationToken ct)
        {
            try
            {
                var last = await scope.ServiceProvider.GetRequiredService<ITagReadingRepository>().GetLatestPerTagAsync(ct);
                _cache.Update(tags, last.Select(r => new OpcReadResult(r.TagDefinitionId, r.Value, false, r.TimestampUtc)));
                _log.LogInformation("Đã nạp {Count} giá trị cuối cùng từ database", last.Count);
            }
            catch (Exception ex)
            {
                _log.LogWarning("Không nạp được giá trị cuối từ database: {Message}", ex.Message);
            }
        }

        private async Task PersistAsync(List<TagReading> pending, CancellationToken ct)
        {
            if (pending.Count == 0) return;
            try
            {
                using var scope = _scopes.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<ITagReadingRepository>();
                await repo.AddRangeAsync(pending, ct);
                pending.Clear();
            }
            catch (Exception ex)
            {
                _log.LogWarning("Ghi SQL Server lỗi: {Message}", ex.Message);
                if (pending.Count > MaxPendingReadings) pending.RemoveRange(0, pending.Count - MaxPendingReadings);
            }
        }
    }
}
