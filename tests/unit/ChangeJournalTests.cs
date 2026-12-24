using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class ChangeJournalTests
    {
        private readonly ChangeJournal _journal = new ChangeJournal();

        private static ChangeJournal.Entry Entry(string command) =>
            new ChangeJournal.Entry { Command = command, Changes = new ModelChanges() };

        [Fact]
        public void UndoesNewestFirst()
        {
            _journal.Add(1, Entry("a"));
            _journal.Add(1, Entry("b"));
            Assert.Equal("b", _journal.Last(1).Command);
            _journal.RemoveLast(1);
            Assert.Equal("a", _journal.Last(1).Command);
            _journal.RemoveLast(1);
            Assert.Null(_journal.Last(1));
            Assert.False(_journal.WasOvertaken(1));
        }

        [Fact]
        public void AnotherChangeMakesEarlierOnesUnreachable()
        {
            _journal.Add(1, Entry("a"));
            _journal.ChangedOutside(1);
            Assert.Null(_journal.Last(1));
            Assert.True(_journal.WasOvertaken(1));

            _journal.Add(1, Entry("b"));
            Assert.False(_journal.WasOvertaken(1));
            _journal.RemoveLast(1);
            Assert.Null(_journal.Last(1));
        }

        [Fact]
        public void DocumentsAreIndependent()
        {
            _journal.Add(1, Entry("a"));
            _journal.ChangedOutside(2);
            Assert.Equal("a", _journal.Last(1).Command);
            Assert.False(_journal.WasOvertaken(2));
        }

        [Fact]
        public void KeepsOnlyTheNetEffectOfSeveralTransactions()
        {
            var changes = new ModelChanges();
            changes.Add(new long[] { 1, 2 }, new long[] { 10, 11 }, new long[0]);
            changes.Add(new long[0], new long[] { 1 }, new long[] { 2, 10, 20 });
            Assert.Equal(2, changes.Transactions);
            Assert.Equal(new long[] { 1 }, changes.Added);
            Assert.Equal(new long[] { 11 }, changes.Modified);
            Assert.Equal(new long[] { 10, 20 }, changes.Deleted.OrderBy(id => id));
        }
    }
}
