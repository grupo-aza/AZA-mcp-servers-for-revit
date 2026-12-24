using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace revit_mcp_plugin.Core
{
    /// <summary>
    /// Accepts connections on a named pipe that only the current Windows user, on this machine, can open.
    /// Has no Revit dependencies so it can be tested outside Revit.
    /// </summary>
    public sealed class PipeListener
    {
        private const int BufferSize = 64 * 1024;

        private readonly string _name;
        private readonly Action<Stream> _serve;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private Thread _thread;

        /// <param name="serve">Talks to one client, on a thread of its own. The connection closes when it returns.</param>
        public PipeListener(string name, Action<Stream> serve)
        {
            _name = name;
            _serve = serve;
        }

        /// <summary>What clients open.</summary>
        public string Address => @"\\.\pipe\" + _name;

        /// <summary>Clients can connect as soon as this returns. Throws if Windows refuses the pipe.</summary>
        public void Start()
        {
            NamedPipeServerStream first = CreatePipe();
            _thread = new Thread(() => Listen(first)) { IsBackground = true };
            _thread.Start();
        }

        /// <summary>Refuses new clients. Those already being served finish their request.</summary>
        public void Stop()
        {
            _stop.Cancel();
            _thread?.Join(1000);
        }

        private void Listen(NamedPipeServerStream waiting)
        {
            try
            {
                while (true)
                {
                    try
                    {
                        waiting.WaitForConnectionAsync(_stop.Token).GetAwaiter().GetResult();
                    }
                    catch (IOException)
                    {
                        // The client left before it was accepted.
                        waiting.Dispose();
                        waiting = CreatePipe();
                        continue;
                    }

                    // Before serving this client, so there is always a pipe for the next one to find.
                    NamedPipeServerStream connected = waiting;
                    waiting = CreatePipe();
                    new Thread(() => Serve(connected)) { IsBackground = true }.Start();
                }
            }
            catch (OperationCanceledException)
            {
                // Stop was called.
            }
            catch (Exception ex)
            {
                // An exception that leaves a thread closes Revit.
                Trace.WriteLine($"AZAMCP stopped accepting connections: {ex}");
            }
            finally
            {
                waiting.Dispose();
            }
        }

        private void Serve(NamedPipeServerStream pipe)
        {
            using (pipe)
            {
                try
                {
                    _serve(pipe);

                    // Closing a pipe can discard what the client hasn't read yet.
                    if (pipe.IsConnected)
                    {
                        pipe.WaitForPipeDrain();
                    }
                }
                catch (Exception ex)
                {
                    // Usually the client left. An exception that leaves a thread closes Revit.
                    Trace.WriteLine($"AZAMCP connection ended: {ex.Message}");
                }
            }
        }

        private NamedPipeServerStream CreatePipe()
        {
            var security = new PipeSecurity();
            using (WindowsIdentity user = WindowsIdentity.GetCurrent())
            {
                security.AddAccessRule(new PipeAccessRule(user.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            }

            // Windows also offers pipes to other computers.
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

#if NETFRAMEWORK
            return new NamedPipeServerStream(
#else
            return NamedPipeServerStreamAcl.Create(
#endif
                _name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, BufferSize, BufferSize, security);
        }
    }
}
