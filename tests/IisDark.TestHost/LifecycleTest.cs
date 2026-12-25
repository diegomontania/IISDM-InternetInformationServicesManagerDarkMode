using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal static class LifecycleTest
    {
        internal const int CustomMessage = 0x8000 + 0x4C;

        private const int WhCbt = 5;
        private const int HcbtCreateWnd = 3;
        private const int HcbtDestroyWnd = 4;
        private const uint WmNcDestroy = 0x0082;

        private static IntPtr _externalHook;
        private static HookProc _externalHookProc;
        private static int _externalCreateCount;
        private static int _externalDestroyCount;
        private static readonly int[] SubclassMessages = new int[3];
        private static readonly int[] SubclassCustomMessages = new int[3];
        private static readonly int[] SubclassNcDestroy = new int[3];

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr SubclassProc(
            IntPtr hWnd,
            uint uMsg,
            IntPtr wParam,
            IntPtr lParam,
            UIntPtr uIdSubclass,
            UIntPtr dwRefData);

        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("comctl32.dll", SetLastError = true)]
        private static extern bool SetWindowSubclass(
            IntPtr hWnd,
            SubclassProc pfnSubclass,
            UIntPtr uIdSubclass,
            UIntPtr dwRefData);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        internal static LifecycleTestReport Run(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            LifecycleTestReport result = new LifecycleTestReport
            {
                MainTitle = "IisDark Lifecycle Main " + tag,
                NestedTitle = "IisDark Lifecycle Nested " + tag,
                PostShutdownTitle = "IisDark Lifecycle PostShutdown " + tag
            };

            LifecycleForm main = null;
            Form postShutdown = null;
            try
            {
                ResetCounters();
                result.Ready = HookRuntime.WaitUntilReady(5000);
                _externalHookProc = new HookProc(ExternalCbtCallback);
                _externalHook = SetWindowsHookEx(
                    WhCbt,
                    _externalHookProc,
                    IntPtr.Zero,
                    GetCurrentThreadId());
                result.ExternalHookInstalled = _externalHook != IntPtr.Zero;
                if (_externalHook == IntPtr.Zero)
                {
                    result.ExternalHookError = Marshal.GetLastWin32Error();
                    throw new InvalidOperationException(
                        "Não foi possível instalar o hook CBT externo: " + result.ExternalHookError);
                }

                main = new LifecycleForm(result.MainTitle, result.NestedTitle);
                main.HandleCreated += delegate
                {
                    result.ExternalSubclass1Installed = InstallExternalSubclass(main.Handle, 1);
                };
                main.Show();
                result.MainHwnd = main.Handle;
                PumpFor(700);

                result.ExternalSubclass2Installed = InstallExternalSubclass(main.Handle, 2);
                SendMessage(main.Handle, (uint)CustomMessage, IntPtr.Zero, IntPtr.Zero);
                PumpFor(150);
                Form nested = main.NestedForm;
                result.NestedCreated = nested != null && nested.IsHandleCreated;
                result.NestedHwnd = nested != null ? nested.Handle : IntPtr.Zero;

                // Segunda mensagem depois da criação aninhada: prova que a cadeia de
                // subclasses continua encaminhando mensagens não tratadas.
                SendMessage(main.Handle, (uint)CustomMessage, IntPtr.Zero, IntPtr.Zero);
                PumpFor(300);
                result.CustomMessagesHandled = main.CustomMessageCount;
                result.ExternalSubclass1Messages = Read(SubclassMessages, 1);
                result.ExternalSubclass2Messages = Read(SubclassMessages, 2);
                result.ExternalSubclass1Custom = Read(SubclassCustomMessages, 1);
                result.ExternalSubclass2Custom = Read(SubclassCustomMessages, 2);

                if (nested != null)
                {
                    nested.Close();
                    PumpFor(200);
                }
                main.Close();
                PumpFor(500);
                result.WndProcNcDestroyCount = main.NcDestroyCount;
                result.ExternalSubclass1NcDestroy = Read(SubclassNcDestroy, 1);
                result.ExternalSubclass2NcDestroy = Read(SubclassNcDestroy, 2);

                result.Shutdown = HookRuntime.Shutdown(5000);
                result.SecondShutdown = HookRuntime.Shutdown(500);
                result.ExternalCreateBeforePostShutdown = Read(ref _externalCreateCount);
                result.ExternalDestroyBeforePostShutdown = Read(ref _externalDestroyCount);

                postShutdown = new Form
                {
                    Text = result.PostShutdownTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(160, 160),
                    Size = new Size(280, 120),
                    ShowInTaskbar = false
                };
                postShutdown.Show();
                PumpFor(200);
                postShutdown.Close();
                PumpFor(200);
                result.ExternalCreateAfterPostShutdown = Read(ref _externalCreateCount);
                result.ExternalDestroyAfterPostShutdown = Read(ref _externalDestroyCount);
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }
            finally
            {
                try
                {
                    if (postShutdown != null)
                    {
                        postShutdown.Dispose();
                    }
                }
                catch
                {
                }

                try
                {
                    if (main != null)
                    {
                        if (main.NestedForm != null)
                        {
                            main.NestedForm.Dispose();
                        }
                        main.Dispose();
                    }
                }
                catch
                {
                }

                if (_externalHook != IntPtr.Zero)
                {
                    result.ExternalHookRemoved = UnhookWindowsHookEx(_externalHook);
                    _externalHook = IntPtr.Zero;
                }
            }

            return result;
        }

        private static bool InstallExternalSubclass(IntPtr hwnd, int which)
        {
            return SetWindowSubclass(
                hwnd,
                ExternalSubclassCallback,
                new UIntPtr((uint)(0x4C4600 + which)),
                new UIntPtr((uint)which));
        }

        private static IntPtr ExternalCbtCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode == HcbtCreateWnd)
                {
                    Interlocked.Increment(ref _externalCreateCount);
                }
                else if (nCode == HcbtDestroyWnd)
                {
                    Interlocked.Increment(ref _externalDestroyCount);
                }
            }
            catch
            {
                // O hook externo é só observação; nunca deve derrubar o host.
            }

            return CallNextHookEx(_externalHook, nCode, wParam, lParam);
        }

        private static IntPtr ExternalSubclassCallback(
            IntPtr hwnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam,
            UIntPtr idSubclass,
            UIntPtr refData)
        {
            int which = (int)refData.ToUInt64();
            if (which >= 1 && which <= 2)
            {
                Interlocked.Increment(ref SubclassMessages[which]);
                if (message == CustomMessage)
                {
                    Interlocked.Increment(ref SubclassCustomMessages[which]);
                }
                else if (message == WmNcDestroy)
                {
                    Interlocked.Increment(ref SubclassNcDestroy[which]);
                }
            }

            return DefSubclassProc(hwnd, message, wParam, lParam);
        }

        private static void ResetCounters()
        {
            Interlocked.Exchange(ref _externalCreateCount, 0);
            Interlocked.Exchange(ref _externalDestroyCount, 0);
            for (int index = 0; index < SubclassMessages.Length; index++)
            {
                Interlocked.Exchange(ref SubclassMessages[index], 0);
                Interlocked.Exchange(ref SubclassCustomMessages[index], 0);
                Interlocked.Exchange(ref SubclassNcDestroy[index], 0);
            }
        }

        private static int Read(int[] counters, int index)
        {
            return Interlocked.CompareExchange(ref counters[index], 0, 0);
        }

        private static int Read(ref int counter)
        {
            return Interlocked.CompareExchange(ref counter, 0, 0);
        }

        private static void PumpFor(int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        private sealed class LifecycleForm : Form
        {
            private readonly string _nestedTitle;
            private Form _nestedForm;

            internal LifecycleForm(string title, string nestedTitle)
            {
                Text = title;
                _nestedTitle = nestedTitle;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(180, 140);
                Size = new Size(420, 240);
                ShowInTaskbar = false;
            }

            internal Form NestedForm
            {
                get { return _nestedForm; }
            }

            internal int CustomMessageCount;
            internal int NcDestroyCount;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == (int)WmNcDestroy)
                {
                    NcDestroyCount++;
                }

                base.WndProc(ref m);

                if (m.Msg == LifecycleTest.CustomMessage)
                {
                    CustomMessageCount++;
                    if (_nestedForm == null && !IsDisposed)
                    {
                        _nestedForm = new Form
                        {
                            Text = _nestedTitle,
                            StartPosition = FormStartPosition.Manual,
                            Location = new Point(460, 300),
                            ClientSize = new Size(300, 150),
                            FormBorderStyle = FormBorderStyle.FixedDialog,
                            MaximizeBox = false,
                            MinimizeBox = false,
                            ShowInTaskbar = false
                        };
                        _nestedForm.Show(this);
                    }
                }
            }
        }
    }

    internal sealed class LifecycleTestReport
    {
        internal bool Ready;
        internal bool Shutdown;
        internal bool SecondShutdown;
        internal bool ExternalHookInstalled;
        internal bool ExternalHookRemoved;
        internal int ExternalHookError;
        internal bool ExternalSubclass1Installed;
        internal bool ExternalSubclass2Installed;
        internal int ExternalSubclass1Messages;
        internal int ExternalSubclass2Messages;
        internal int ExternalSubclass1Custom;
        internal int ExternalSubclass2Custom;
        internal int ExternalSubclass1NcDestroy;
        internal int ExternalSubclass2NcDestroy;
        internal int CustomMessagesHandled;
        internal int WndProcNcDestroyCount;
        internal int ExternalCreateBeforePostShutdown;
        internal int ExternalCreateAfterPostShutdown;
        internal int ExternalDestroyBeforePostShutdown;
        internal int ExternalDestroyAfterPostShutdown;
        internal bool NestedCreated;
        internal IntPtr MainHwnd;
        internal IntPtr NestedHwnd;
        internal string MainTitle;
        internal string NestedTitle;
        internal string PostShutdownTitle;
        internal string Error;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("lifecycleTestReady=" + Ready);
            builder.AppendLine("lifecycleTestShutdown=" + Shutdown);
            builder.AppendLine("lifecycleTestSecondShutdown=" + SecondShutdown);
            builder.AppendLine("lifecycleTestExternalHookInstalled=" + ExternalHookInstalled);
            builder.AppendLine("lifecycleTestExternalHookRemoved=" + ExternalHookRemoved);
            builder.AppendLine("lifecycleTestExternalHookError=" + ExternalHookError);
            builder.AppendLine("lifecycleTestExternalSubclass1Installed=" + ExternalSubclass1Installed);
            builder.AppendLine("lifecycleTestExternalSubclass2Installed=" + ExternalSubclass2Installed);
            builder.AppendLine("lifecycleTestExternalSubclass1Messages=" + ExternalSubclass1Messages);
            builder.AppendLine("lifecycleTestExternalSubclass2Messages=" + ExternalSubclass2Messages);
            builder.AppendLine("lifecycleTestExternalSubclass1Custom=" + ExternalSubclass1Custom);
            builder.AppendLine("lifecycleTestExternalSubclass2Custom=" + ExternalSubclass2Custom);
            builder.AppendLine("lifecycleTestExternalSubclass1NcDestroy=" + ExternalSubclass1NcDestroy);
            builder.AppendLine("lifecycleTestExternalSubclass2NcDestroy=" + ExternalSubclass2NcDestroy);
            builder.AppendLine("lifecycleTestCustomMessagesHandled=" + CustomMessagesHandled);
            builder.AppendLine("lifecycleTestWndProcNcDestroyCount=" + WndProcNcDestroyCount);
            builder.AppendLine("lifecycleTestExternalCreateBeforePostShutdown=" + ExternalCreateBeforePostShutdown);
            builder.AppendLine("lifecycleTestExternalCreateAfterPostShutdown=" + ExternalCreateAfterPostShutdown);
            builder.AppendLine("lifecycleTestExternalDestroyBeforePostShutdown=" + ExternalDestroyBeforePostShutdown);
            builder.AppendLine("lifecycleTestExternalDestroyAfterPostShutdown=" + ExternalDestroyAfterPostShutdown);
            builder.AppendLine("lifecycleTestNestedCreated=" + NestedCreated);
            builder.AppendLine("lifecycleTestMainHwnd=0x" + MainHwnd.ToInt64().ToString("X"));
            builder.AppendLine("lifecycleTestNestedHwnd=0x" + NestedHwnd.ToInt64().ToString("X"));
            builder.AppendLine("lifecycleTestMainTitle=" + MainTitle);
            builder.AppendLine("lifecycleTestNestedTitle=" + NestedTitle);
            builder.AppendLine("lifecycleTestPostShutdownTitle=" + PostShutdownTitle);
            builder.AppendLine("lifecycleTestError=" + (Error ?? string.Empty));
            return builder.ToString();
        }
    }
}
