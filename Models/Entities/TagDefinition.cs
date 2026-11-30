namespace MetalCoreHMIOverview.Models.Entities
{
    public enum TagMetric
    {
        Status = 0,
        Pressure = 1,
        Actual = 2,
        Standard = 3
    }

    public class TagDefinition
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string NodeId { get; set; } = string.Empty;

        public int MachineNo { get; set; }

        public int ConnectionId { get; set; } = 1;

        public string Section { get; set; } = string.Empty;

        public TagMetric Metric { get; set; }
        public string Unit { get; set; } = string.Empty;

        public double? Standard { get; set; }
        public double? Tolerance { get; set; }

        public double Scale { get; set; } = 1;

        public bool IsEnabled { get; set; } = true;

        public List<TagReading> Readings { get; set; } = new();
    }
}
