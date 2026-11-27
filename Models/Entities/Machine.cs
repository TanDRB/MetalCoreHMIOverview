namespace MetalCoreHMIOverview.Models.Entities
{
    public class Machine
    {
        public int MachineNo { get; set; }

        public string Name { get; set; } = string.Empty;

        public int ConnectionId { get; set; }

        public bool IsEnabled { get; set; } = true;
    }
}
