using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using Microsoft.Extensions.Options;

namespace MetalCoreHMIOverview.Services
{
    public interface IOpcUaClientPool : IAsyncDisposable
    {
        IReadOnlyList<IOpcUaClient> Clients { get; }
        IOpcUaClient GetOrCreate(KepwareConnection connection);
        IOpcUaClient? Find(int connectionId);
        Task RetainAsync(IReadOnlyCollection<int> connectionIds);
    }

    public sealed class OpcUaClientPool : IOpcUaClientPool
    {
        private readonly OpcUaOptions _options;
        private readonly ILoggerFactory _loggerFactory;
        private readonly object _gate = new();
        private readonly Dictionary<int, (OpcUaConnectionSettings Settings, IOpcUaClient Client)> _clients = new();

        public OpcUaClientPool(IOptions<OpcUaOptions> options, ILoggerFactory loggerFactory)
        {
            _options = options.Value;
            _loggerFactory = loggerFactory;
        }

        public IReadOnlyList<IOpcUaClient> Clients
        {
            get
            {
                lock (_gate) return _clients.Values.Select(c => c.Client).ToList();
            }
        }

        public IOpcUaClient? Find(int connectionId)
        {
            lock (_gate) return _clients.TryGetValue(connectionId, out var entry) ? entry.Client : null;
        }

        public IOpcUaClient GetOrCreate(KepwareConnection connection)
        {
            var settings = ToSettings(connection);
            IOpcUaClient? replaced = null;
            IOpcUaClient client;
            lock (_gate)
            {
                if (_clients.TryGetValue(connection.Id, out var entry))
                {
                    if (entry.Settings == settings) return entry.Client;
                    replaced = entry.Client;
                }
                client = new OpcUaClient(settings, _options, _loggerFactory.CreateLogger<OpcUaClient>());
                _clients[connection.Id] = (settings, client);
            }
            if (replaced != null) _ = replaced.DisposeAsync().AsTask();
            return client;
        }

        public async Task RetainAsync(IReadOnlyCollection<int> connectionIds)
        {
            List<IOpcUaClient> removed;
            lock (_gate)
            {
                var staleIds = _clients.Keys.Where(id => !connectionIds.Contains(id)).ToList();
                removed = staleIds.Select(id => _clients[id].Client).ToList();
                foreach (var id in staleIds) _clients.Remove(id);
            }
            foreach (var client in removed) await client.DisposeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            List<IOpcUaClient> all;
            lock (_gate)
            {
                all = _clients.Values.Select(c => c.Client).ToList();
                _clients.Clear();
            }
            foreach (var client in all) await client.DisposeAsync();
        }

        private OpcUaConnectionSettings ToSettings(KepwareConnection connection)
        {
            var ownCredentials = !string.IsNullOrWhiteSpace(connection.Username);
            return new OpcUaConnectionSettings(
                connection.Id,
                connection.Name,
                connection.EndpointUrl,
                ownCredentials ? connection.Username : _options.Username,
                ownCredentials ? connection.Password : _options.Password);
        }
    }
}
