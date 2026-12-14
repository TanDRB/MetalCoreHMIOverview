using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.SignalR;

namespace MetalCoreHMIOverview.Hubs
{
    public class HmiRealtimeHub : Hub
    {
        public const string Path = "/hubs/hmi-realtime";
        public const string StatusMessage = "status";
        public const string TagsMessage = "tags";

        private static readonly string ServerStartId = DateTime.UtcNow.Ticks.ToString();
        private readonly ITagService _tags;
        private readonly ScreenRegistry _screens;

        public HmiRealtimeHub(ITagService tags, ScreenRegistry screens)
        {
            _tags = tags;
            _screens = screens;
        }

        public static object StatusOf(ITagService tags) => new { connected = tags.GetStatus().IsConnected, version = ServerStartId };

        public async Task JoinScreen(string screen)
        {
            if (!ScreenData.IsValid(screen)) return;
            var previous = _screens.Set(Context.ConnectionId, screen);
            if (previous != null && previous != screen) await Groups.RemoveFromGroupAsync(Context.ConnectionId, previous);
            await Groups.AddToGroupAsync(Context.ConnectionId, screen);
            await Clients.Caller.SendAsync(StatusMessage, StatusOf(_tags));
            await Clients.Caller.SendAsync(TagsMessage, ScreenData.Filter(_tags.GetLatest(), screen));
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            _screens.Remove(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
