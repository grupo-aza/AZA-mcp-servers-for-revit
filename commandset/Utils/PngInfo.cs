namespace RevitMCPCommandSet.Utils
{
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class PngInfo
    {
        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>Reads the size from the file itself, since Revit doesn't always export the size it was asked for.</summary>
        public static (int Width, int Height) ReadSize(byte[] file)
        {
            if (file.Length < 24 || !file.Take(8).SequenceEqual(Signature))
            {
                throw new InvalidOperationException("Revit didn't export a PNG image.");
            }

            return (ReadInt(file, 16), ReadInt(file, 20));
        }

        private static int ReadInt(byte[] file, int at) =>
            file[at] << 24 | file[at + 1] << 16 | file[at + 2] << 8 | file[at + 3];
    }
}
