using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public sealed class ExportTests : IDisposable
    {
        private readonly string _target = Path.Combine(Path.GetTempPath(), $"azamcp-test-{Guid.NewGuid():N}");

        public void Dispose()
        {
            if (Directory.Exists(_target))
            {
                Directory.Delete(_target, true);
            }
        }

        private List<string> Export(string content, bool overwrite)
        {
            using var folder = new ExportFolder(_target, overwrite);
            File.WriteAllText(Path.Combine(folder.Work, "A101.pdf"), content);
            return folder.Publish();
        }

        [Fact]
        public void ReplacesFilesOnlyWhenAsked()
        {
            string file = Path.Combine(_target, "A101.pdf");
            Assert.Equal(new[] { file }, Export("first", false));
            Assert.Throws<InvalidOperationException>(() => Export("second", false));
            Assert.Equal("first", File.ReadAllText(file));
            Export("third", true);
            Assert.Equal("third", File.ReadAllText(file));
        }

        [Fact]
        public void LeavesNothingBehindWhenTheExportFails()
        {
            string work;
            using (var folder = new ExportFolder(_target, false))
            {
                work = folder.Work;
                Assert.Throws<InvalidOperationException>(() => folder.Publish());
            }

            Assert.False(Directory.Exists(work));
            Assert.False(Directory.Exists(_target));
        }

        [Fact]
        public void RefusesARelativeFolder()
        {
            Assert.Throws<ArgumentException>(() => new ExportFolder("PDF", false));
        }

        [Fact]
        public void MakesFileNamesSafeAndUnique()
        {
            Assert.Equal(
                new[] { "HID-01-02 - Térreo", "hid-01-02 - térreo (2)", "sem nome" },
                ExportFolder.UniqueNames(new[] { "HID-01/02 - Térreo", "hid-01:02 - térreo", " . " }));
        }

        [Fact]
        public void QuotesOnlyTheCellsThatNeedIt()
        {
            Assert.Equal(
                "Tubo;2,50 m\r\n\"a;b\";\"25\"\"\"\r\n;\"x\ny\"\r\n",
                Csv.Write(new[] { new[] { "Tubo", "2,50 m" }, new[] { "a;b", "25\"" }, new[] { null, "x\ny" } }));
        }
    }
}
