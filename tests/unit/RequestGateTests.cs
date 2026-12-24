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
    }
}
