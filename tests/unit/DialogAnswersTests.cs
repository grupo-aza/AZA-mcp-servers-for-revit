using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class DialogAnswersTests
    {
        [Theory]
        [InlineData(0, "OK")]        // OK
        [InlineData(1, "Cancel")]    // OK, Cancel
        [InlineData(2, "Abort")]     // Abort, Retry, Ignore
        [InlineData(3, "Cancel")]    // Yes, No, Cancel
        [InlineData(4, "No")]        // Yes, No
        [InlineData(5, "Cancel")]    // Retry, Cancel
        [InlineData(0x34, "No")]     // Yes, No, with a warning icon
        public void DeclinesMessageBoxes(int buttons, string expected)
        {
            Assert.Equal(expected, DialogAnswers.Name(DialogAnswers.ForMessageBox(buttons)));
        }

        [Fact]
        public void AcceptsATaskDialogOnlyAsTheLastResort()
        {
            Assert.Equal(new[] { "Cancel", "Close", "No", "OK" }, DialogAnswers.ForTaskDialog.Select(DialogAnswers.Name));
        }
    }
}
