namespace MetalCoreHMIOverview.Models.Entities
{
    public class KepwareConnection
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string EndpointUrl { get; set; } = string.Empty;

        public string? Username { get; set; }

        public string? Password { get; set; }

        public bool IsEnabled { get; set; } = true;
    }
}
