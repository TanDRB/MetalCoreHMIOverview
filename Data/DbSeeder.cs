using MetalCoreHMIOverview.Models;
using MetalCoreHMIOverview.Models.Entities;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Services;
using Microsoft.EntityFrameworkCore;

namespace MetalCoreHMIOverview.Data
{
    public static class DbSeeder
    {
        public const int DefaultConnectionId = 1;

        public static async Task SeedAsync(AppDbContext db, OpcUaOptions options, CancellationToken ct = default)
        {
            if (!await db.KepwareConnections.AnyAsync(ct))
            {
                db.KepwareConnections.Add(DefaultConnection(options));
                await db.SaveChangesAsync(ct);
            }
            if (!await db.TagTemplates.AnyAsync(ct))
            {
                db.TagTemplates.AddRange(TagFactory.DefaultTemplates.Select(t => new TagTemplate { Key = t.Key, NodeIdPattern = t.Value }));
                await db.SaveChangesAsync(ct);
            }
            if (!await db.TagDefinitions.AnyAsync(ct))
            {
                db.TagDefinitions.AddRange(DefaultTags());
                await db.SaveChangesAsync(ct);
            }
            if (!await db.Machines.AnyAsync(ct))
            {
                var connectionId = await db.KepwareConnections.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(ct);
                var machineNos = await db.TagDefinitions.Select(t => t.MachineNo).Distinct().OrderBy(n => n).ToListAsync(ct);
                db.Machines.AddRange(machineNos.Select(no => new Machine { MachineNo = no, Name = DefaultMachineName(no), ConnectionId = connectionId }));
                await db.SaveChangesAsync(ct);
            }
        }

        public static KepwareConnection DefaultConnection(OpcUaOptions options) => new()
        {
            Name = "Kepware",
            EndpointUrl = options.EndpointUrl
        };

        public static string DefaultMachineName(int machineNo) => $"Sơn gang cầu #{machineNo:00}";

        public static List<TagDefinition> DefaultTags()
        {
            var tags = new List<TagDefinition>();
            for (var machineNo = 1; machineNo <= MachineConfig.DefaultCount; machineNo++)
            {
                tags.AddRange(TagFactory.CreateForMachine(machineNo, DefaultConnectionId, TagFactory.DefaultTemplates));
            }
            for (var i = 0; i < tags.Count; i++) tags[i].Id = i + 1;
            return tags;
        }
    }
}
