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
        private const int RetryLoadSeconds = 5;
        private const int FallbackRetrySeconds = 60;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IOpcUaClientPool _clientPool;
        private readonly ITagCache _cache;
        private readonly IMachineCatalog _machineCatalog;
        private readonly ITagReloadSignal _reloadSignal;
        private readonly OpcUaOptions _options;
        private readonly ILogger<TagCollectorWorker> _logger;

        public TagCollectorWorker(IServiceScopeFactory scopeFactory, IOpcUaClientPool clientPool, ITagCache cache,
            IMachineCatalog machineCatalog, ITagReloadSignal reloadSignal, IOptions<OpcUaOptions> options, ILogger<TagCollectorWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _clientPool = clientPool;
            _cache = cache;
            _machineCatalog = machineCatalog;
            _reloadSignal = reloadSignal;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var tags = new List<TagDefinition>();
            var groups = new List<(KepwareConnection Connection, List<TagDefinition> Tags)>();
            var scaleByTag = new Dictionary<int, double>();
            var nextReloadUtc = DateTime.MinValue;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (DateTime.UtcNow >= nextReloadUtc || _reloadSignal.Consume())
                    {
                        var configuration = await LoadConfigurationAsync(stoppingToken);
                        tags = configuration.Tags;
                        scaleByTag = tags.ToDictionary(t => t.Id, t => t.Scale);
                        groups = configuration.Connections
                            .Select(c => (Connection: c, Tags: tags.Where(t => t.ConnectionId == c.Id).ToList()))
                            .Where(g => g.Tags.Count > 0)
                            .ToList();
                        await _clientPool.RetainAsync(groups.Select(g => g.Connection.Id).ToList());
                        await _machineCatalog.RefreshAsync(stoppingToken);
                        var reloadAfterSeconds = tags.Count == 0 ? RetryLoadSeconds : configuration.IsFallback ? FallbackRetrySeconds : _options.ReloadTagsIntervalSec;
                        nextReloadUtc = DateTime.UtcNow.AddSeconds(reloadAfterSeconds);
                    }
                    var results = await Task.WhenAll(groups.Select(g => _clientPool.GetOrCreate(g.Connection).GetLatestSamplesAsync(g.Tags, stoppingToken)));
                    var samples = results.SelectMany(r => r).ToList();
                    var scaledSamples = samples
                        .Select(s => s.Value.HasValue && scaleByTag.TryGetValue(s.TagId, out var scale) && scale != 1
                            ? s with { Value = Math.Round(s.Value.Value * scale, 4) }
                            : s)
                        .ToList();
                    _cache.Update(tags, scaledSamples);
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

        private async Task<ActiveConfiguration> LoadConfigurationAsync(CancellationToken ct)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var configuration = await scope.ServiceProvider.GetRequiredService<ISettingsRepository>().GetActiveConfigurationAsync(ct);
                if (configuration.Tags.Count > 0) return configuration;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("Không đọc được cấu hình từ database, dùng cấu hình mặc định: {Message}", ex.Message);
            }
            var connection = DbSeeder.DefaultConnection(_options);
            connection.Id = DbSeeder.DefaultConnectionId;
            return new ActiveConfiguration(new List<KepwareConnection> { connection }, new List<Machine>(), DbSeeder.DefaultTags(), IsFallback: true);
        }
    }
}
