using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Services
{
    public interface IOpcUaClient : IAsyncDisposable
    {
        bool IsConnected { get; }
        string? LastError { get; }

        Task<IReadOnlyList<OpcReadResult>> ReadAsync(IReadOnlyList<TagDefinition> tags, CancellationToken ct);

        Task<IReadOnlyList<OpcNodeDto>> BrowseAsync(string? nodeId, CancellationToken ct);
    }
}
