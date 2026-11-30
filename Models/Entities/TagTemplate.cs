namespace MetalCoreHMIOverview.Models.Entities
{
    public class TagTemplate
    {
        public int Id { get; set; }

        public string Key { get; set; } = string.Empty;

        public string NodeIdPattern { get; set; } = string.Empty;
    }
}
