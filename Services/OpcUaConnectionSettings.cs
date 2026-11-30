namespace MetalCoreHMIOverview.Services
{
    public record OpcUaConnectionSettings(int ConnectionId, string Name, string EndpointUrl, string? Username, string? Password);
}
