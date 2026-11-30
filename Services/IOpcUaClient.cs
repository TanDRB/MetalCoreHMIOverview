using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Services
{
    public interface IOpcUaClient : IAsyncDisposable
    {
        int ConnectionId { get; }
        string Name { get; }
        string EndpointUrl { get; }
        bool IsConnected { get; }
        string? LastError { get; }
        Task<IReadOnlyList<OpcSample>> GetLatestSamplesAsync(IReadOnlyList<TagDefinition> tags, CancellationToken ct);
    }
}
