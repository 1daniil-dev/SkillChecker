namespace SkillChecker.Common.Protocol
{
    // Между независимыми соединениями делим только бюджет памяти, но не состояние передачи.
    internal sealed class TransferBudget
    {
        public static TransferBudget Shared { get; } = new(4);
        public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan TransferTimeout = TimeSpan.FromSeconds(60);
        public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(90);

        private readonly SemaphoreSlim _preparing;
        private readonly SemaphoreSlim _receiving;
        private readonly TimeSpan _wait;

        public TransferBudget(int slots, TimeSpan? wait = null)
        {
            _preparing = new SemaphoreSlim(slots, slots);
            _receiving = new SemaphoreSlim(slots, slots);
            _wait = wait ?? TimeSpan.FromSeconds(8);
        }

        public Task<IDisposable> PrepareAsync(CancellationToken token) => EnterAsync(_preparing, token);
        public Task<IDisposable> ReceiveAsync(CancellationToken token) => EnterAsync(_receiving, token);

        private async Task<IDisposable> EnterAsync(SemaphoreSlim queue, CancellationToken token)
        {
            if (!await queue.WaitAsync(_wait, token).ConfigureAwait(false))
                throw new TimeoutException("Превышено время ожидания свободного места для передачи.");
            return new Reservation(queue);
        }

        private sealed class Reservation(SemaphoreSlim queue) : IDisposable
        {
            private SemaphoreSlim? _queue = queue;
            public void Dispose() => Interlocked.Exchange(ref _queue, null)?.Release();
        }
    }

    internal sealed class TransferTimeout : IDisposable
    {
        private readonly CancellationTokenSource _total;
        private readonly CancellationTokenSource _idle;

        public TransferTimeout(CancellationToken token, TimeSpan? total = null)
        {
            _total = CancellationTokenSource.CreateLinkedTokenSource(token);
            _total.CancelAfter(total ?? TransferBudget.TransferTimeout);
            _idle = CancellationTokenSource.CreateLinkedTokenSource(_total.Token);
            Progress();
        }

        public CancellationToken Token => _idle.Token;

        public void Progress() => _idle.CancelAfter(TransferBudget.IdleTimeout);

        public void Dispose()
        {
            _idle.Dispose();
            _total.Dispose();
        }
    }
}
