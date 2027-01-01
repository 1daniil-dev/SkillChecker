using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class TransferBudgetTests
    {
        [Fact]
        public async Task PreparationCannotBlockReceivingAndReservationsAreReturnedOnce()
        {
            var budget = new TransferBudget(1, TimeSpan.Zero);
            var held = await budget.PrepareAsync(default);
            using var incoming = await budget.ReceiveAsync(default);
            await Assert.ThrowsAsync<TimeoutException>(() => budget.PrepareAsync(default));
            held.Dispose();
            held.Dispose();
            using var next = await budget.PrepareAsync(default);
            await Assert.ThrowsAsync<TimeoutException>(() => budget.PrepareAsync(default));
        }

        [Fact]
        public async Task CancellationDoesNotConsumeCapacity()
        {
            var budget = new TransferBudget(1);
            using var stop = new CancellationTokenSource();
            using (await budget.ReceiveAsync(default))
            {
                var waiting = budget.ReceiveAsync(stop.Token);
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
            }
            using var free = await budget.ReceiveAsync(default);
        }

        [Fact]
        public async Task ProgressCannotExtendOverallLimit()
        {
            using var timeout = new TransferTimeout(default, TimeSpan.FromMilliseconds(50));
            timeout.Progress();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(2000, timeout.Token));
        }
    }
}
