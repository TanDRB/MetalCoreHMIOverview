namespace MetalCoreHMIOverview.Models.Dtos
{
    public class LoginInput
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    public record ConnectionDto(int Id, string Name, string EndpointUrl, string? Username, bool HasPassword, bool IsEnabled, bool IsConnected, string? LastError);

    public class ConnectionInput
    {
        public string Name { get; set; } = string.Empty;
        public string EndpointUrl { get; set; } = string.Empty;
        public string? Username { get; set; }
        public string? Password { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public record MachineDto(int MachineNo, string Name, int ConnectionId, bool IsEnabled);

    public class MachineInput
    {
        public int? MachineNo { get; set; }
        public string Name { get; set; } = string.Empty;
        public int ConnectionId { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public record LimitsDto(int MachineNo, string Name, double? TemperatureStandard, double? TemperatureTolerance, double? Stage1Tolerance, double? Stage2Tolerance);

    public class LimitsInput
    {
        public double TemperatureStandard { get; set; }
        public double TemperatureTolerance { get; set; }
        public double Stage1Tolerance { get; set; }
        public double Stage2Tolerance { get; set; }
    }

    public record TagConfigDto(int Id, string Name, string Section, string Metric, string Unit, string NodeId, double Scale, bool IsEnabled);

    public class TagConfigInput
    {
        public string NodeId { get; set; } = string.Empty;
        public double Scale { get; set; } = 1;
        public bool IsEnabled { get; set; } = true;
    }

    public class SettingsException : Exception
    {
        public SettingsException(string message) : base(message) { }
    }
}
