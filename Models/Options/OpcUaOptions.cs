namespace MetalCoreHMIOverview.Models.Options
{
    public class OpcUaOptions
    {
        public string EndpointUrl { get; set; } = "opc.tcp://192.168.41.30:49320";
        public string ApplicationName { get; set; } = "MetalCoreHMI";

        public string? Username { get; set; }
        public string? Password { get; set; }

        public int SessionTimeoutMs { get; set; } = 60000;
        public int PollIntervalMs { get; set; } = 1000;

        public int UiRefreshMs { get; set; } = 1000;

        public int PersistIntervalSec { get; set; } = 10;
        public int HistoryHeartbeatSec { get; set; } = 60;
        public double HistoryMinIntervalSec { get; set; } = 1;

        public int StaleValueHoldSec { get; set; } = 60;

        public int ReloadTagsIntervalSec { get; set; } = 60;

        public int RetentionDays { get; set; } = 30;
    }
}
