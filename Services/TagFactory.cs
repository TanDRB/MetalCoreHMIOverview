using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Services
{
    public static class TagTemplateKeys
    {
        public const string Status = "Status";
        public const string Temperature = "Temperature";
        public const string Pressure = "Pressure";
        public const string ViscosityActual = "ViscosityActual";
        public const string ViscosityStandard = "ViscosityStandard";

        public static readonly string[] All = { Status, Temperature, Pressure, ViscosityActual, ViscosityStandard };
    }

    public static class TagFactory
    {
        public const string MachineSection = "Machine";
        public const string TemperatureSection = "Temperature";
        public const string StagePrefix = "Stage";
        public const int StageCount = 2;
        public const double DefaultTemperatureStandard = 75;
        public const double DefaultTemperatureTolerance = 10;
        public const double DefaultViscosityTolerance = 0.5;
        public const double ViscosityScale = 0.1;

        public static IReadOnlyDictionary<string, string> DefaultTemplates { get; } = new Dictionary<string, string>
        {
            [TagTemplateKeys.Status] = "ns=2;s=Metalcore.CTL.on#{N}",
            [TagTemplateKeys.Temperature] = "ns=2;s=Metalcore.CTL.Temp#{N}",
            [TagTemplateKeys.Pressure] = "ns=2;s=Metalcore#{N}.viscosity#{N}-{S}.PPM",
            [TagTemplateKeys.ViscosityActual] = "ns=2;s=Metalcore#{N}.viscosity#{N}-{S}.VISCOSITY TT",
            [TagTemplateKeys.ViscosityStandard] = "ns=2;s=Metalcore#{N}.viscosity#{N}-{S}.VISCOSITY TC"
        };

        public static string BuildNodeId(string pattern, int machineNo, int? stage) =>
            pattern.Replace("{N}", machineNo.ToString()).Replace("{S}", stage?.ToString() ?? string.Empty);

        public static string? TemplateKeyOf(TagDefinition tag)
        {
            if (tag.Section == MachineSection && tag.Metric == TagMetric.Status) return TagTemplateKeys.Status;
            if (tag.Section == TemperatureSection && tag.Metric == TagMetric.Actual) return TagTemplateKeys.Temperature;
            if (!tag.Section.StartsWith(StagePrefix)) return null;
            return tag.Metric switch
            {
                TagMetric.Pressure => TagTemplateKeys.Pressure,
                TagMetric.Actual => TagTemplateKeys.ViscosityActual,
                TagMetric.Standard => TagTemplateKeys.ViscosityStandard,
                _ => null
            };
        }

        public static int? StageOf(TagDefinition tag) =>
            tag.Section.StartsWith(StagePrefix) && int.TryParse(tag.Section[StagePrefix.Length..], out var stage) ? stage : null;

        public static List<TagDefinition> CreateForMachine(int machineNo, int connectionId, IReadOnlyDictionary<string, string> templates)
        {
            var prefix = $"M{machineNo:00}";
            var tags = new List<TagDefinition>
            {
                new()
                {
                    Name = $"{prefix}.Status", NodeId = BuildNodeId(templates[TagTemplateKeys.Status], machineNo, null),
                    MachineNo = machineNo, ConnectionId = connectionId, Section = MachineSection, Metric = TagMetric.Status
                },
                new()
                {
                    Name = $"{prefix}.Temperature.Actual", NodeId = BuildNodeId(templates[TagTemplateKeys.Temperature], machineNo, null),
                    MachineNo = machineNo, ConnectionId = connectionId, Section = TemperatureSection, Metric = TagMetric.Actual,
                    Unit = "°C", Standard = DefaultTemperatureStandard, Tolerance = DefaultTemperatureTolerance
                }
            };
            for (var stage = 1; stage <= StageCount; stage++)
            {
                var section = $"{StagePrefix}{stage}";
                var standard = stage == 1 ? 16.0 : 19.0;
                tags.Add(new TagDefinition
                {
                    Name = $"{prefix}.{section}.Pressure", NodeId = BuildNodeId(templates[TagTemplateKeys.Pressure], machineNo, stage),
                    MachineNo = machineNo, ConnectionId = connectionId, Section = section, Metric = TagMetric.Pressure, Unit = "PPM"
                });
                tags.Add(new TagDefinition
                {
                    Name = $"{prefix}.{section}.Actual", NodeId = BuildNodeId(templates[TagTemplateKeys.ViscosityActual], machineNo, stage),
                    MachineNo = machineNo, ConnectionId = connectionId, Section = section, Metric = TagMetric.Actual,
                    Unit = "s", Standard = standard, Tolerance = DefaultViscosityTolerance, Scale = ViscosityScale
                });
                tags.Add(new TagDefinition
                {
                    Name = $"{prefix}.{section}.Standard", NodeId = BuildNodeId(templates[TagTemplateKeys.ViscosityStandard], machineNo, stage),
                    MachineNo = machineNo, ConnectionId = connectionId, Section = section, Metric = TagMetric.Standard, Unit = "s", Scale = ViscosityScale
                });
            }
            return tags;
        }
    }
}
