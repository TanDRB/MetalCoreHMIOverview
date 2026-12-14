namespace MetalCoreHMIOverview.Models.Entities
{
    public class TagReading
    {
        public long Id { get; set; }
        public int TagDefinitionId { get; set; }
        public TagDefinition? TagDefinition { get; set; }

        public double? Value { get; set; }

        public bool IsGood { get; set; }

        public DateTime TimestampUtc { get; set; }
    }
}
