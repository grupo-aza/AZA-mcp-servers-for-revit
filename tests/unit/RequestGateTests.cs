using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class RequestGateTests
    {
        [Fact]
        public void ACancelledRequestNeverRuns()
        {
            var gate = new RequestGate();
            Assert.False(gate.Wait(gate.Begin(), 10));
            Assert.Null(gate.TryStart());
            Assert.False(gate.IsBusy);
        }

        [Fact]
        public void AFastHandlerIsNotReportedAsATimeout()
        {
            var gate = new RequestGate();
            RequestGate.Run run = gate.Begin();
            gate.Finish(gate.TryStart(), null);
            Assert.True(gate.Wait(run, 10));
        }

        [Fact]
        public void ARunningRequestBlocksTheNextOne()
        {
            var gate = new RequestGate();
            gate.Begin();
            gate.TryStart();
            Assert.Throws<InvalidOperationException>(() => gate.Begin());
        }

        [Fact]
        public void AnOpenDialogEndsTheWaitEarlyAndCancelsTheRequest()
        {
            var gate = new RequestGate();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            Assert.False(gate.Wait(gate.Begin(), 30000, () => true));
            Assert.True(waited.ElapsedMilliseconds < 5000);
            Assert.Null(gate.TryStart());
        }

        [Fact]
        public async Task ADialogOpenedByARunningCommandDoesNotCancelIt()
        {
            var gate = new RequestGate();
            RequestGate.Run run = gate.Begin();
            gate.TryStart();
            Task<bool> wait = Task.Run(() => gate.Wait(run, 30000, () => true));
            await Task.Delay(800);
            Assert.False(wait.IsCompleted);
            gate.Finish(run, null);
            Assert.True(await wait);
        }

        [Fact]
        public void TheTimeoutIsKeptWhenNothingBlocks()
        {
            var gate = new RequestGate();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            Assert.False(gate.Wait(gate.Begin(), 1200, () => false));
            Assert.InRange(waited.ElapsedMilliseconds, 1150, 4000);
        }
    }
}
