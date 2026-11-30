namespace MetalCoreHMIOverview.Services
{
    public interface ITagReloadSignal
    {
        void Request();
        bool Consume();
    }

    public sealed class TagReloadSignal : ITagReloadSignal
    {
        private int _pending;

        public void Request() => Interlocked.Exchange(ref _pending, 1);

        public bool Consume() => Interlocked.Exchange(ref _pending, 0) == 1;
    }
}
