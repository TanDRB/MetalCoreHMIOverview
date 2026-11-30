using MetalCoreHMIOverview.Models.Dtos;

namespace MetalCoreHMIOverview.Services
{
    public static class ScreenData
    {
        private const string Overview = "ovw";
        private const string Viscosity = "visc";
        private const string MachinePrefix = "mach-";

        public static bool IsValid(string? screen) =>
            screen is Overview or Viscosity || TryGetMachineNo(screen, out _);

        public static IReadOnlyList<TagValueDto> Filter(IReadOnlyList<TagValueDto> values, string screen)
        {
            if (screen == Overview) return values.Where(v => v.Section is "Temperature" or "Machine").ToList();
            if (screen == Viscosity) return values.Where(v => v.Section is "Stage1" or "Stage2" or "Machine").ToList();
            return TryGetMachineNo(screen, out var machineNo)
                ? values.Where(v => v.MachineNo == machineNo).ToList()
                : Array.Empty<TagValueDto>();
        }

        private static bool TryGetMachineNo(string? screen, out int machineNo)
        {
            machineNo = 0;
            return screen != null && screen.StartsWith(MachinePrefix, StringComparison.Ordinal)
                && int.TryParse(screen.AsSpan(MachinePrefix.Length), out machineNo) && machineNo > 0;
        }
    }
}
