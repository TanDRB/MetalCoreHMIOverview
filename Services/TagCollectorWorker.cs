using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Repositories;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Services
{
    public class TagCollectorWorker : BackgroundService
    {
        private const int MaxPendingReadings = 50_000;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IOpcUaClient _opcClient;
        private readonly ITagCache _cache;
        private readonly OpcUaOptions _options;
        private readonly ILogger<TagCollectorWorker> _logger;
        private readonly Dictionary<int, (double Value, DateTime SampledAtUtc, DateTime SavedAtUtc)> _lastSavedByTag = new();

        public TagCollectorWorker(IServiceScopeFactory scopeFactory, IOpcUaClient opcClient, ITagCache cache,
            IOptions<OpcUaOptions> options, ILogger<TagCollectorWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _opcClient = opcClient;
            _cache = cache;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var tags = new List<TagDefinition>();
            var scaleByTag = new Dictionary<int, double>();
            var nextReloadUtc = DateTime.MinValue;
            var nextSaveUtc = DateTime.UtcNow.AddSeconds(_options.PersistIntervalSec);
            var nextCleanupUtc = DateTime.UtcNow.AddMinutes(1);
            var pendingReadings = new List<TagReading>();
            var restoredLastKnown = false;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (DateTime.UtcNow >= nextReloadUtc)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        tags = await LoadTagDefinitionsAsync(scope, stoppingToken);
                        scaleByTag = tags.ToDictionary(t => t.Id, t => t.Scale);
                        _cache.Update(tags, tags.Select(t => new OpcSample(t.Id, null, false, DateTime.UtcNow)));
                        if (!restoredLastKnown)
                        {
                            restoredLastKnown = true;
                            await RestoreLastKnownValuesAsync(scope, tags, stoppingToken);
                        }
                        nextReloadUtc = DateTime.UtcNow.AddSeconds(_options.ReloadTagsIntervalSec);
                    }
                    var samples = await _opcClient.GetLatestSamplesAsync(tags, stoppingToken);
                    var scaledSamples = samples
                        .Select(s => s.Value.HasValue && scaleByTag.TryGetValue(s.TagId, out var scale) && scale != 1
                            ? s with { Value = Math.Round(s.Value.Value * scale, 4) }
                            : s)
                        .ToList();
                    _cache.Update(tags, scaledSamples);
                    CollectChangedReadings(scaledSamples, pendingReadings);
                    if (DateTime.UtcNow >= nextSaveUtc)
                    {
                        nextSaveUtc = DateTime.UtcNow.AddSeconds(_options.PersistIntervalSec);
                        await SaveReadingsAsync(pendingReadings, stoppingToken);
                    }
                    if (_options.RetentionDays > 0 && DateTime.UtcNow >= nextCleanupUtc)
                    {
                        nextCleanupUtc = DateTime.UtcNow.AddHours(1);
                        using var scope = _scopeFactory.CreateScope();
                        var readings = scope.ServiceProvider.GetRequiredService<ITagReadingRepository>();
                        var deleted = await readings.DeleteOlderThanAsync(DateTime.UtcNow.AddDays(-_options.RetentionDays), stoppingToken);
                        if (deleted > 0) _logger.LogInformation("Đã xóa {Count} bản ghi lịch sử cũ", deleted);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi vòng đọc dữ liệu");
                }
                try { await Task.Delay(_options.PollIntervalMs, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        private void CollectChangedReadings(IEnumerable<OpcSample> samples, List<TagReading> pendingReadings)
        {
            var heartbeat = TimeSpan.FromSeconds(_options.HistoryHeartbeatSec);
            var minInterval = TimeSpan.FromSeconds(Math.Max(0, _options.HistoryMinIntervalSec));
            var now = DateTime.UtcNow;
            foreach (var sample in samples)
            {
                if (!sample.Value.HasValue) continue;
                var changed = !_lastSavedByTag.TryGetValue(sample.TagId, out var last)
                    || (last.Value != sample.Value.Value && now - last.SavedAtUtc >= minInterval)
                    || sample.TimestampUtc - last.SampledAtUtc >= heartbeat;
                if (!changed) continue;
                _lastSavedByTag[sample.TagId] = (sample.Value.Value, sample.TimestampUtc, now);
                pendingReadings.Add(new TagReading
                {
                    TagDefinitionId = sample.TagId,
                    Value = sample.Value,
                    IsGood = sample.IsGood,
                    TimestampUtc = sample.TimestampUtc
                });
            }
        }

        private async Task<List<TagDefinition>> LoadTagDefinitionsAsync(IServiceScope scope, CancellationToken ct)
        {
            try
            {
                var definitions = await scope.ServiceProvider.GetRequiredService<ITagDefinitionRepository>().GetEnabledTagsAsync(ct);
                if (definitions.Count > 0) return definitions;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("Không đọc được danh sách tag từ database, dùng danh sách mặc định: {Message}", ex.Message);
            }
            return DbSeeder.DefaultTags();
        }

        private async Task RestoreLastKnownValuesAsync(IServiceScope scope, List<TagDefinition> tags, CancellationToken ct)
        {
            try
            {
                var lastReadings = await scope.ServiceProvider.GetRequiredService<ITagReadingRepository>().GetLatestReadingPerTagAsync(ct);
                _cache.Update(tags, lastReadings.Select(r => new OpcSample(r.TagDefinitionId, r.Value, false, r.TimestampUtc)));
                _logger.LogInformation("Đã nạp {Count} giá trị cuối cùng từ database", lastReadings.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Không nạp được giá trị cuối từ database: {Message}", ex.Message);
            }
        }

        private async Task SaveReadingsAsync(List<TagReading> pendingReadings, CancellationToken ct)
        {
            if (pendingReadings.Count == 0) return;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var readings = scope.ServiceProvider.GetRequiredService<ITagReadingRepository>();
                await readings.AddReadingsAsync(pendingReadings, ct);
                pendingReadings.Clear();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Ghi SQL Server lỗi: {Message}", ex.Message);
                if (pendingReadings.Count > MaxPendingReadings) pendingReadings.RemoveRange(0, pendingReadings.Count - MaxPendingReadings);
            }
        }
    }
}
