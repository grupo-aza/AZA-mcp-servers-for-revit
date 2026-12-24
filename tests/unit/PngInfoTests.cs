using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class PngInfoTests
    {
        [Fact]
        public void ReadsTheSizeFromTheHeader()
        {
            byte[] png =
            {
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52,
                0, 0, 0x06, 0x20, 0, 0, 0x03, 0xE8
            };
            Assert.Equal((1568, 1000), PngInfo.ReadSize(png));
        }

        [Fact]
        public void RejectsOtherFiles() =>
            Assert.Throws<InvalidOperationException>(() => PngInfo.ReadSize(new byte[100]));
    }
}
