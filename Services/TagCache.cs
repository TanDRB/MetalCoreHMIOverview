using System.Collections.Concurrent;
using MetalCoreHMIOverview.Models.Dtos;
using MetalCoreHMIOverview.Models.Entities;

namespace MetalCoreHMIOverview.Services
{
    public interface ITagCache
    {
        void Update(IEnumerable<TagDefinition> definitions, IEnumerable<OpcSample> samples);
        IReadOnlyList<TagValueDto> GetAll();
        DateTime? LastReadUtc { get; }
        int TagCount { get; }
        long Version { get; }
        Task<long> WaitForChangeAsync(long lastVersion, TimeSpan timeout, CancellationToken ct);
    }

    public sealed class TagCache : ITagCache
    {
        private readonly ConcurrentDictionary<int, TagValueDto> _latestByTag = new();
        private readonly object _signalLock = new();
        private TaskCompletionSource _changeSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long _lastReadTicks;
        private long _version;

        public DateTime? LastReadUtc => _lastReadTicks == 0 ? null : new DateTime(Interlocked.Read(ref _lastReadTicks), DateTimeKind.Utc);

        public int TagCount => _latestByTag.Count;

        public long Version => Interlocked.Read(ref _version);

        public void Update(IEnumerable<TagDefinition> definitions, IEnumerable<OpcSample> samples)
        {
            var definitionById = definitions.ToDictionary(d => d.Id);
            var changed = false;
            foreach (var received in samples)
            {
                if (!definitionById.TryGetValue(received.TagId, out var definition)) continue;
                var sample = received;
                if (sample.Value == null && _latestByTag.TryGetValue(sample.TagId, out var previous) && previous.Value != null)
                    sample = new OpcSample(sample.TagId, previous.Value, false, previous.TimestampUtc);
                if (!_latestByTag.TryGetValue(sample.TagId, out var current) || current.Value != sample.Value || current.IsGood != sample.IsGood
                    || current.Standard != definition.Standard || current.Tolerance != definition.Tolerance)
                    changed = true;
                _latestByTag[sample.TagId] = new TagValueDto
                {
                    TagId = definition.Id,
                    Name = definition.Name,
                    MachineNo = definition.MachineNo,
                    Section = definition.Section,
                    Metric = definition.Metric,
                    Unit = definition.Unit,
                    Standard = definition.Standard,
                    Tolerance = definition.Tolerance,
                    Value = sample.Value,
                    IsGood = sample.IsGood,
                    TimestampUtc = sample.TimestampUtc
                };
                Interlocked.Exchange(ref _lastReadTicks, Math.Max(Interlocked.Read(ref _lastReadTicks), received.TimestampUtc.Ticks));
            }
            foreach (var id in _latestByTag.Keys.Where(id => !definitionById.ContainsKey(id)))
                if (_latestByTag.TryRemove(id, out _)) changed = true;
            if (changed) SignalChange();
        }

        public IReadOnlyList<TagValueDto> GetAll() =>
            _latestByTag.Values.OrderBy(v => v.MachineNo).ThenBy(v => v.Name).ToList();

        public async Task<long> WaitForChangeAsync(long lastVersion, TimeSpan timeout, CancellationToken ct)
        {
            Task waiter;
            lock (_signalLock)
            {
                if (Version != lastVersion) return Version;
                waiter = _changeSignal.Task;
            }
            await Task.WhenAny(waiter, Task.Delay(timeout, ct));
            ct.ThrowIfCancellationRequested();
            return Version;
        }

        private void SignalChange()
        {
            TaskCompletionSource previousSignal;
            lock (_signalLock)
            {
                Interlocked.Increment(ref _version);
                previousSignal = _changeSignal;
                _changeSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            previousSignal.TrySetResult();
        }
    }
}
