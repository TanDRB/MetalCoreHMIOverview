using System.Collections.Concurrent;

namespace MetalCoreHMIOverview.Services
{
    public sealed class ScreenRegistry
    {
        private readonly ConcurrentDictionary<string, string> _screenByConnection = new();

        public string? Set(string connectionId, string screen)
        {
            var previous = _screenByConnection.TryGetValue(connectionId, out var current) ? current : null;
            _screenByConnection[connectionId] = screen;
            return previous;
        }

        public void Remove(string connectionId) => _screenByConnection.TryRemove(connectionId, out _);

        public IReadOnlyList<string> ActiveScreens() => _screenByConnection.Values.Distinct().ToList();
    }
}
