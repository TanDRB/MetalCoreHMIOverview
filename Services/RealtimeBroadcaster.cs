using MetalCoreHMIOverview.Hubs;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Options;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Services
{
    public class RealtimeBroadcaster : BackgroundService
    {
        private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan FullRefresh = TimeSpan.FromSeconds(10);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<HmiRealtimeHub> _hub;
        private readonly ITagCache _cache;
        private readonly ScreenRegistry _screens;
        private readonly int _uiRefreshMs;
        private readonly ILogger<RealtimeBroadcaster> _logger;
        private readonly Dictionary<int, TagValueDto> _sentByTag = new();
        private DateTime _nextFullRefreshUtc = DateTime.MinValue;

        public RealtimeBroadcaster(IServiceScopeFactory scopeFactory, IHubContext<HmiRealtimeHub> hub, ITagCache cache,
            ScreenRegistry screens, IOptions<OpcUaOptions> options, ILogger<RealtimeBroadcaster> logger)
        {
            _scopeFactory = scopeFactory;
            _hub = hub;
            _cache = cache;
            _screens = screens;
            _uiRefreshMs = Math.Clamp(options.Value.UiRefreshMs, 100, 10000);
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var version = -1L;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var sentVersion = version;
                    version = await _cache.WaitForChangeAsync(version, Heartbeat, stoppingToken);
                    await BroadcastAsync(version != sentVersion, stoppingToken);
                    await Task.Delay(_uiRefreshMs, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi gửi dữ liệu realtime");
                    await Task.Delay(Heartbeat, stoppingToken);
                }
            }
        }

        private async Task BroadcastAsync(bool changed, CancellationToken ct)
        {
            var screens = _screens.ActiveScreens();
            if (screens.Count == 0)
            {
                _sentByTag.Clear();
                return;
            }
            using var scope = _scopeFactory.CreateScope();
            var tags = scope.ServiceProvider.GetRequiredService<ITagService>();
            await _hub.Clients.All.SendAsync(HmiRealtimeHub.StatusMessage, HmiRealtimeHub.StatusOf(tags), ct);
            var full = DateTime.UtcNow >= _nextFullRefreshUtc;
            if (!changed && !full) return;
            var values = TakeUnsent(tags.GetLatest(), full);
            foreach (var screen in screens)
            {
                var filtered = ScreenData.Filter(values, screen);
                if (filtered.Count > 0) await _hub.Clients.Group(screen).SendAsync(HmiRealtimeHub.TagsMessage, filtered, ct);
            }
        }

        private IReadOnlyList<TagValueDto> TakeUnsent(IReadOnlyList<TagValueDto> latest, bool full)
        {
            if (full) _nextFullRefreshUtc = DateTime.UtcNow.Add(FullRefresh);
            var unsent = latest
                .Where(v => full || !_sentByTag.TryGetValue(v.TagId, out var sent) || sent with { TimestampUtc = v.TimestampUtc } != v)
                .ToList();
            foreach (var value in unsent) _sentByTag[value.TagId] = value;
            return unsent;
        }
    }
}
