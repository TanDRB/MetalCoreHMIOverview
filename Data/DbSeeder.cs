using MetalCoreHMIOverview.Models;
using MetalCoreHMIOverview.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Data
{
    public static class DbSeeder
    {
        private const string KepwareChannel = "ns=2;s=Metalcore";

        public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
        {
            if (await db.TagDefinitions.AnyAsync(ct)) return;
            db.TagDefinitions.AddRange(DefaultTags());
            await db.SaveChangesAsync(ct);
        }

        public static List<TagDefinition> DefaultTags()
        {
            var tags = new List<TagDefinition>();
            for (var machineNo = 1; machineNo <= MachineConfig.Count; machineNo++)
            {
                var prefix = $"M{machineNo:00}";
                tags.Add(new TagDefinition { Name = $"{prefix}.Status", NodeId = $"{KepwareChannel}.CTL.on#{machineNo}", MachineNo = machineNo, Section = "Machine", Metric = TagMetric.Status });
                tags.Add(new TagDefinition { Name = $"{prefix}.Temperature.Actual", NodeId = $"{KepwareChannel}.CTL.Temp#{machineNo}", MachineNo = machineNo, Section = "Temperature", Metric = TagMetric.Actual, Unit = "°C", Standard = 75, Tolerance = 10 });
                for (var stage = 1; stage <= 2; stage++)
                {
                    var device = $"{KepwareChannel}#{machineNo}.viscosity#{machineNo}-{stage}";
                    var section = $"Stage{stage}";
                    var standard = stage == 1 ? 16.0 : 19.0;
                    tags.Add(new TagDefinition { Name = $"{prefix}.{section}.Pressure", NodeId = $"{device}.PPM", MachineNo = machineNo, Section = section, Metric = TagMetric.Pressure, Unit = "PPM" });
                    tags.Add(new TagDefinition { Name = $"{prefix}.{section}.Actual", NodeId = $"{device}.VISCOSITY TT", MachineNo = machineNo, Section = section, Metric = TagMetric.Actual, Unit = "s", Standard = standard, Tolerance = 0.5, Scale = 0.1 });
                    tags.Add(new TagDefinition { Name = $"{prefix}.{section}.Standard", NodeId = $"{device}.VISCOSITY TC", MachineNo = machineNo, Section = section, Metric = TagMetric.Standard, Unit = "s", Scale = 0.1 });
                }
            }
            for (var i = 0; i < tags.Count; i++) tags[i].Id = i + 1;
            return tags;
        }
    }
}
