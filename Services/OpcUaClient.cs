using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using Opc.Ua;
using Opc.Ua.Client;
using ISession = Opc.Ua.Client.ISession;

#pragma warning disable CS0618
namespace MetalCoreHMIOverview.Services
{
    public sealed class OpcUaClient : IOpcUaClient
    {
        private const int ReconnectDelaySeconds = 5;
        private const int OperationTimeoutMs = 15000;
        private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan PublishingStoppedLimit = TimeSpan.FromSeconds(30);
        private static readonly SemaphoreSlim ApplicationConfigLock = new(1, 1);
        private static ApplicationConfiguration? SharedApplicationConfig;
        private readonly OpcUaConnectionSettings _connection;
        private readonly OpcUaOptions _options;
        private readonly ILogger<OpcUaClient> _logger;
        private readonly SemaphoreSlim _connectLock = new(1, 1);
        private readonly ConcurrentDictionary<int, OpcSample> _latestSampleByTag = new();
        private static readonly TimeSpan BadLogInterval = TimeSpan.FromMinutes(10);
        private readonly ConcurrentDictionary<int, byte> _badQualityLogged = new();
        private readonly ConcurrentDictionary<int, DateTime> _lastBadLogUtc = new();
        private readonly ConcurrentDictionary<int, (double Value, DateTime AtUtc)> _lastGoodByTag = new();
        private ISession? _session;
        private Subscription? _subscription;
        private ISession? _subscribedSession;
        private IReadOnlyList<TagDefinition>? _subscribedTags;
        private string _subscribedTagsKey = string.Empty;
        private DateTime _nextConnectAttemptUtc = DateTime.MinValue;
        private const int KeepAliveFailuresBeforeFault = 4;
        private volatile bool _sessionFaulted;
        private int _keepAliveFailures;
        private DateTime? _publishingStoppedSinceUtc;

        public OpcUaClient(OpcUaConnectionSettings connection, OpcUaOptions options, ILogger<OpcUaClient> logger)
        {
            _connection = connection;
            _options = options;
            _logger = logger;
        }

        public int ConnectionId => _connection.ConnectionId;

        public string Name => _connection.Name;

        public string EndpointUrl => _connection.EndpointUrl;

        public bool IsConnected => _session?.Connected == true && !_sessionFaulted;

        public string? LastError { get; private set; }

        public async Task<IReadOnlyList<OpcSample>> GetLatestSamplesAsync(IReadOnlyList<TagDefinition> tags, CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            if (tags.Count == 0) return Array.Empty<OpcSample>();
            if (now < _nextConnectAttemptUtc) return EmptySamples(tags, now);
            try
            {
                var session = await EnsureConnectedAsync(ct);
                if (_sessionFaulted) throw new InvalidOperationException("Mất liên lạc với máy chủ Kepware (keep-alive thất bại)");
                var sessionChanged = !ReferenceEquals(session, _subscribedSession);
                if (_subscription == null || sessionChanged || !ReferenceEquals(tags, _subscribedTags))
                {
                    var tagsKey = string.Join('|', tags.Select(t => $"{t.Id}:{t.NodeId}"));
                    if (_subscription == null || sessionChanged || tagsKey != _subscribedTagsKey)
                        await CreateSubscriptionAsync(session, tags, tagsKey, ct);
                    _subscribedTags = tags;
                }
                ThrowIfPublishingStopped(now);
                LastError = null;
                return tags
                    .Select(t => HoldRecentValue(_latestSampleByTag.TryGetValue(t.Id, out var sample) ? sample : new OpcSample(t.Id, null, false, now), now))
                    .ToList();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                LastError = ex.Message;
                _nextConnectAttemptUtc = DateTime.UtcNow.AddSeconds(ReconnectDelaySeconds);
                _logger.LogWarning("OPC UA lỗi: {Message}. Thử lại sau {Seconds} giây", ex.Message, ReconnectDelaySeconds);
                await DisconnectAsync();
                return EmptySamples(tags, now);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await DisconnectAsync();
            _connectLock.Dispose();
        }

        private void ThrowIfPublishingStopped(DateTime now)
        {
            if (_subscription is not { PublishingStopped: true })
            {
                _publishingStoppedSinceUtc = null;
                return;
            }
            _publishingStoppedSinceUtc ??= now;
            if (now - _publishingStoppedSinceUtc < PublishingStoppedLimit) return;
            _publishingStoppedSinceUtc = null;
            throw new InvalidOperationException("Kepware ngừng gửi dữ liệu, kết nối lại");
        }

        private OpcSample HoldRecentValue(OpcSample sample, DateTime now)
        {
            if (sample.Value.HasValue) return sample;
            if (!_lastGoodByTag.TryGetValue(sample.TagId, out var last)) return sample;
            if ((now - last.AtUtc).TotalSeconds > _options.StaleValueHoldSec) return sample;
            return sample with { Value = last.Value };
        }

        private IReadOnlyList<OpcSample> EmptySamples(IReadOnlyList<TagDefinition> tags, DateTime now) =>
            tags.Select(t => HoldRecentValue(new OpcSample(t.Id, null, false, now), now)).ToList();

        private async Task CreateSubscriptionAsync(ISession session, IReadOnlyList<TagDefinition> tags, string tagsKey, CancellationToken ct)
        {
            await RemoveSubscriptionAsync();
            _badQualityLogged.Clear();
            var subscription = new Subscription(session.DefaultSubscription)
            {
                PublishingInterval = _options.PollIntervalMs,
                KeepAliveCount = 10,
                LifetimeCount = 100,
                PublishingEnabled = true,
                DisplayName = "MetalCoreHMI"
            };
            foreach (var tag in tags)
            {
                if (!NodeId.TryParse(tag.NodeId, out var nodeId))
                {
                    _logger.LogWarning("Bỏ qua tag {Name}: NodeId không hợp lệ ({NodeId})", tag.Name, tag.NodeId);
                    continue;
                }
                var item = new MonitoredItem(subscription.DefaultItem)
                {
                    StartNodeId = nodeId,
                    AttributeId = Attributes.Value,
                    DisplayName = tag.Id.ToString(),
                    SamplingInterval = _options.PollIntervalMs,
                    QueueSize = 1,
                    DiscardOldest = true
                };
                item.Notification += OnValueChanged;
                subscription.AddItem(item);
            }
            session.AddSubscription(subscription);
            await subscription.CreateAsync(ct);
            foreach (var item in subscription.MonitoredItems.Where(i => i.Status?.Error != null && ServiceResult.IsBad(i.Status.Error)))
            {
                _logger.LogWarning("Kepware không đọc được tag {TagId} {NodeId}: {Error}", item.DisplayName, item.StartNodeId, item.Status?.Error?.StatusCode);
                if (int.TryParse(item.DisplayName, out var failedTagId))
                    _latestSampleByTag[failedTagId] = new OpcSample(failedTagId, null, false, DateTime.UtcNow, item.Status?.Error?.StatusCode.ToString());
            }
            _subscription = subscription;
            _subscribedSession = session;
            _subscribedTagsKey = tagsKey;
            _logger.LogInformation("Đã đăng ký {Count} tag với Kepware", tags.Count);
        }

        private bool CanLogBadQuality(int tagId)
        {
            var now = DateTime.UtcNow;
            if (_lastBadLogUtc.TryGetValue(tagId, out var last) && now - last < BadLogInterval) return false;
            _lastBadLogUtc[tagId] = now;
            return true;
        }

        private void OnValueChanged(MonitoredItem item, MonitoredItemNotificationEventArgs e)
        {
            if (!int.TryParse(item.DisplayName, out var tagId)) return;
            foreach (var value in item.DequeueValues())
            {
                var isGood = StatusCode.IsGood(value.StatusCode);
                if (!isGood && !_badQualityLogged.ContainsKey(tagId) && CanLogBadQuality(tagId))
                {
                    _badQualityLogged.TryAdd(tagId, 0);
                    _logger.LogWarning("Tag {TagId} {NodeId} có chất lượng xấu: {Status}", tagId, item.StartNodeId, value.StatusCode);
                }
                if (isGood && _badQualityLogged.TryRemove(tagId, out _))
                    _logger.LogInformation("Tag {TagId} {NodeId} đã phục hồi chất lượng tốt", tagId, item.StartNodeId);
                var number = ToDouble(value.Value);
                if (number.HasValue) _lastGoodByTag[tagId] = (number.Value, DateTime.UtcNow);
                _latestSampleByTag[tagId] = new OpcSample(tagId, number, isGood, DateTime.UtcNow, value.StatusCode.ToString());
            }
        }

        private async Task RemoveSubscriptionAsync()
        {
            var subscription = _subscription;
            var session = _subscribedSession;
            _subscription = null;
            _subscribedSession = null;
            _subscribedTags = null;
            _subscribedTagsKey = string.Empty;
            if (subscription == null) return;
            try { if (session != null && session.Connected) await session.RemoveSubscriptionAsync(subscription).WaitAsync(CloseTimeout); } catch { }
            try { subscription.Dispose(); } catch { }
        }

        private async Task<ISession> EnsureConnectedAsync(CancellationToken ct)
        {
            if (_session is { Connected: true }) return _session;
            await _connectLock.WaitAsync(ct);
            try
            {
                if (_session is { Connected: true }) return _session;
                await DisconnectAsync();
                var applicationConfig = await GetApplicationConfigurationAsync();
                _logger.LogInformation("Kết nối OPC UA {Name}: {Url}", _connection.Name, _connection.EndpointUrl);
                var endpointDescription = CoreClientUtils.SelectEndpoint(applicationConfig, _connection.EndpointUrl, useSecurity: false);
                var endpoint = new ConfiguredEndpoint(null, endpointDescription, EndpointConfiguration.Create(applicationConfig));
                IUserIdentity identity = string.IsNullOrWhiteSpace(_connection.Username)
                    ? new UserIdentity(new AnonymousIdentityToken())
                    : new UserIdentity(_connection.Username, Encoding.UTF8.GetBytes(_connection.Password ?? string.Empty));
                _session = await Session.Create(
                    applicationConfig, endpoint, false, _options.ApplicationName,
                    (uint)_options.SessionTimeoutMs, identity, null, ct);
                _sessionFaulted = false;
                _keepAliveFailures = 0;
                _session.KeepAlive += OnKeepAlive;
                _logger.LogInformation("Đã kết nối OPC UA {Name} ({Url})", _connection.Name, _connection.EndpointUrl);
                return _session;
            }
            finally
            {
                _connectLock.Release();
            }
        }

        private async Task<ApplicationConfiguration> GetApplicationConfigurationAsync()
        {
            if (SharedApplicationConfig != null) return SharedApplicationConfig;
            await ApplicationConfigLock.WaitAsync();
            try
            {
                return SharedApplicationConfig ??= await CreateApplicationConfigurationAsync();
            }
            finally
            {
                ApplicationConfigLock.Release();
            }
        }

        private async Task<ApplicationConfiguration> CreateApplicationConfigurationAsync()
        {
            var pkiRoot = Path.Combine(AppContext.BaseDirectory, "pki");
            CertificateTrustList TrustStore(string name) => new() { StoreType = "Directory", StorePath = Path.Combine(pkiRoot, name) };
            var config = new ApplicationConfiguration
            {
                ApplicationName = _options.ApplicationName,
                ApplicationType = ApplicationType.Client,
                ApplicationUri = $"urn:{Utils.GetHostName()}:{_options.ApplicationName}",
                SecurityConfiguration = new SecurityConfiguration
                {
                    ApplicationCertificate = new CertificateIdentifier
                    {
                        StoreType = "Directory",
                        StorePath = Path.Combine(pkiRoot, "own"),
                        SubjectName = $"CN={_options.ApplicationName}"
                    },
                    TrustedIssuerCertificates = TrustStore("issuer"),
                    TrustedPeerCertificates = TrustStore("trusted"),
                    RejectedCertificateStore = TrustStore("rejected"),
                    AutoAcceptUntrustedCertificates = true,
                    AddAppCertToTrustedStore = true
                },
                TransportConfigurations = new TransportConfigurationCollection(),
                TransportQuotas = new TransportQuotas { OperationTimeout = OperationTimeoutMs },
                ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = _options.SessionTimeoutMs }
            };
            await config.ValidateAsync(ApplicationType.Client);
            config.CertificateValidator.CertificateValidation += (_, e) => e.Accept = true;
            return config;
        }

        private async Task DisconnectAsync()
        {
            await RemoveSubscriptionAsync();
            var session = _session;
            _session = null;
            _sessionFaulted = false;
            if (session == null) return;
            session.KeepAlive -= OnKeepAlive;
            try { await session.CloseAsync().WaitAsync(CloseTimeout); } catch { }
            session.Dispose();
        }

        private void OnKeepAlive(ISession session, KeepAliveEventArgs e)
        {
            if (!ServiceResult.IsBad(e.Status))
            {
                _keepAliveFailures = 0;
                return;
            }
            if (Interlocked.Increment(ref _keepAliveFailures) >= KeepAliveFailuresBeforeFault) _sessionFaulted = true;
        }

        private static double? ToDouble(object? value)
        {
            try
            {
                return value switch
                {
                    null => null,
                    bool flag => flag ? 1 : 0,
                    string text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
                    _ => Convert.ToDouble(value, CultureInfo.InvariantCulture)
                };
            }
            catch { return null; }
        }
    }
}
