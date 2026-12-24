namespace RevitMCPCommandSet.Utils
{
    /// <summary>Picks the answer that declines what a dialog proposes, for dialogs nobody is there to read.</summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class DialogAnswers
    {
        private const int Ok = 1;
        private const int Cancel = 2;
        private const int Abort = 3;
        private const int No = 7;
        private const int Close = 8;

        /// <summary>
        /// The answers to try, in order. Revit doesn't say which buttons a task dialog has, but refuses an answer
        /// the dialog can't give. OK comes last: it accepts what the dialog says.
        /// </summary>
        public static IReadOnlyList<int> ForTaskDialog { get; } = new[] { Cancel, Close, No, Ok };

        /// <param name="buttons">Windows' message box type, whose low four bits say which buttons it has.</param>
        public static int ForMessageBox(int buttons)
        {
            switch (buttons & 0xF)
            {
                case 0: return Ok; // OK is its only button.
                case 2: return Abort; // Abort, Retry, Ignore.
                case 4: return No; // Yes, No.
                default: return Cancel;
            }
        }

        public static string Name(int answer)
        {
            switch (answer)
            {
                case Ok: return "OK";
                case Cancel: return "Cancel";
                case Abort: return "Abort";
                case No: return "No";
                case Close: return "Close";
                default: return answer.ToString();
            }
        }
    }
}
