using System.IO.Pipes;
using System.Text;
using revit_mcp_plugin.Core;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class PipeListenerTests
    {
        private static NamedPipeClientStream Connect(PipeListener listener, int timeout = 3000)
        {
            var client = new NamedPipeClientStream(".", listener.Address.Substring(@"\\.\pipe\".Length), PipeDirection.InOut);
            client.Connect(timeout);
            return client;
        }

        private static PipeListener Start(Action<Stream> serve)
        {
            var listener = new PipeListener($"azamcp-test-{Guid.NewGuid():N}", serve);
            listener.Start();
            return listener;
        }

        [Fact]
        public void ServesClientsAtTheSameTimeAndDeliversLargeReplies()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            byte[] reply = Encoding.UTF8.GetBytes(new string('x', 1_000_000));
            using var release = new ManualResetEventSlim();
            PipeListener listener = Start(stream =>
            {
                if (stream.ReadByte() == 1)
                {
                    release.Wait(5000);
                }

                stream.Write(reply, 0, reply.Length);
            });

            using NamedPipeClientStream stuck = Connect(listener);
            stuck.WriteByte(1);
            for (int i = 0; i < 20; i++)
            {
                using NamedPipeClientStream client = Connect(listener);
                client.WriteByte(0);
                Assert.Equal(reply.Length, ReadAll(client));
            }

            release.Set();
            Assert.Equal(reply.Length, ReadAll(stuck));
            listener.Stop();
        }

        [Fact]
        public void SurvivesClientsThatLeaveAndFailures()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            PipeListener listener = Start(stream =>
            {
                if (stream.ReadByte() == 1)
                {
                    throw new InvalidOperationException("Failed on purpose.");
                }

                stream.WriteByte(7);
            });
            for (int i = 0; i < 20; i++)
            {
                Connect(listener).Dispose();
                using NamedPipeClientStream failing = Connect(listener);
                failing.WriteByte(1);
                Assert.Equal(-1, failing.ReadByte());
            }

            using NamedPipeClientStream client = Connect(listener);
            client.WriteByte(0);
            Assert.Equal(7, client.ReadByte());
            listener.Stop();
        }

        [Fact]
        public void RefusesClientsAfterStop()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            PipeListener listener = Start(_ => { });
            listener.Stop();
            Assert.Throws<TimeoutException>(() => Connect(listener, 200));
        }

        private static int ReadAll(Stream stream)
        {
            var buffer = new byte[65536];
            int total = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
            }

            return total;
        }
    }
}
