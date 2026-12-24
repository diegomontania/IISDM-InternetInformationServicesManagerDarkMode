using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                bool createSecondDomain = Array.IndexOf(args, "--second-domain") >= 0;
                bool runWindowTest = Array.IndexOf(args, "--window-test") >= 0;
                string reportPath = Environment.GetEnvironmentVariable("IISDARK_TESTHOST_REPORT");
                string runId = Environment.GetEnvironmentVariable("IISDARK_RUN_ID") ?? string.Empty;

                if (createSecondDomain)
                {
                    AppDomain secondDomain = AppDomain.CreateDomain("IisDark.Tests.SecondDomain");
                    AppDomain.Unload(secondDomain);
                }

                WindowTestReport windowReport = null;
                if (runWindowTest)
                {
                    windowReport = RunWindowTest(runId);
                }

                if (!string.IsNullOrEmpty(reportPath))
                {
                    StringBuilder report = new StringBuilder();
                    report.AppendLine("pid=" + GetCurrentProcessId());
                    report.AppendLine("envAsmAfterClr=" + (Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_ASM") != null));
                    report.AppendLine("envTypeAfterClr=" + (Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_TYPE") != null));
                    report.AppendLine("runId=" + runId);
                    report.AppendLine("secondDomainCreated=" + createSecondDomain);
                    report.AppendLine("windowTest=" + runWindowTest);
                    if (windowReport != null)
                    {
                        report.Append(windowReport.ToReportText());
                    }

                    string temporaryPath = reportPath + ".tmp";
                    File.WriteAllText(temporaryPath, report.ToString(), new UTF8Encoding(false));
                    if (File.Exists(reportPath))
                    {
                        File.Delete(reportPath);
                    }

                    File.Move(temporaryPath, reportPath);
                }

                int holdMilliseconds;
                if (int.TryParse(Environment.GetEnvironmentVariable("IISDARK_TESTHOST_HOLD_MS"), out holdMilliseconds)
                    && holdMilliseconds > 0)
                {
                    Thread.Sleep(Math.Min(holdMilliseconds, 10000));
                }

                return 0;
            }
            catch (Exception exception)
            {
                try
                {
                    Console.Error.WriteLine(exception);
                }
                catch
                {
                    // O host de teste não pode falhar ao relatar.
                }

                return 1;
            }
        }

        private static WindowTestReport RunWindowTest(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            string mainTitle = "IisDark Main " + tag;
            string ownedTitle = "IisDark Owned " + tag;
            string childTitle = "IisDark Child " + tag;
            string secondTitle = "IisDark Second " + tag;
            string secondChildTitle = "IisDark Second Child " + tag;
            string postShutdownTitle = "IisDark PostShutdown " + tag;

            WindowTestReport result = new WindowTestReport
            {
                MainTitle = mainTitle,
                OwnedTitle = ownedTitle,
                ChildTitle = childTitle,
                SecondTitle = secondTitle,
                SecondChildTitle = secondChildTitle,
                PostShutdownTitle = postShutdownTitle,
                Ready = HookRuntime.WaitUntilReady(5000)
            };

            Form main = null;
            Form owned = null;
            try
            {
                main = new Form
                {
                    Text = mainTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(80, 80),
                    Size = new Size(420, 260),
                    ShowInTaskbar = false
                };
                Button childButton = new Button
                {
                    Text = childTitle,
                    Location = new Point(20, 20),
                    Size = new Size(260, 32)
                };
                main.Controls.Add(childButton);
                main.Show();
                PumpFor(200);
                result.MainHwnd = main.Handle;
                result.ChildHwnd = childButton.Handle;

                owned = new Form
                {
                    Text = ownedTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(140, 140),
                    Size = new Size(300, 160),
                    ShowInTaskbar = false
                };
                owned.Show(main);
                PumpFor(200);
                result.OwnedHwnd = owned.Handle;

                SecondStaThreadHost second = new SecondStaThreadHost();
                second.Start(secondTitle, secondChildTitle);
                result.SecondThreadReady = second.WaitUntilReady(5000);
                PumpFor(500);
                second.CreateChild();
                PumpFor(500);
                result.SecondThreadFormHwnd = second.FormHwnd;
                result.SecondThreadChildHwnd = second.ChildHwnd;

                childButton.Dispose();
                owned.Close();
                main.Close();
                PumpFor(300);

                result.Shutdown = HookRuntime.Shutdown(5000);
                result.SecondThreadClosed = second.CloseAndJoin(5000);
                result.SecondThreadExited = second.Exited;
                result.SecondThreadError = second.Error;
                PumpFor(200);

                using (Form postShutdown = new Form
                {
                    Text = postShutdownTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(160, 160),
                    Size = new Size(280, 120),
                    ShowInTaskbar = false
                })
                {
                    postShutdown.Show();
                    PumpFor(200);
                    postShutdown.Close();
                    PumpFor(200);
                }
            }
            finally
            {
                if (owned != null)
                {
                    try { owned.Dispose(); } catch { }
                }

                if (main != null)
                {
                    try { main.Dispose(); } catch { }
                }
            }

            return result;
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

        private static int GetCurrentProcessId()
        {
            return System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        private sealed class WindowTestReport
        {
            internal bool Ready;
            internal bool Shutdown;
            internal string MainTitle;
            internal string OwnedTitle;
            internal string ChildTitle;
            internal string SecondTitle;
            internal string SecondChildTitle;
            internal string PostShutdownTitle;
            internal IntPtr MainHwnd;
            internal IntPtr OwnedHwnd;
            internal IntPtr ChildHwnd;
            internal IntPtr SecondThreadFormHwnd;
            internal IntPtr SecondThreadChildHwnd;
            internal bool SecondThreadExited;
            internal string SecondThreadError;
            internal bool SecondThreadReady;
            internal bool SecondThreadClosed;

            internal string ToReportText()
            {
                StringBuilder builder = new StringBuilder();
                builder.AppendLine("windowTestReady=" + Ready);
                builder.AppendLine("windowTestShutdown=" + Shutdown);
                builder.AppendLine("windowTestSecondThreadExited=" + SecondThreadExited);
                builder.AppendLine("windowTestSecondThreadReady=" + SecondThreadReady);
                builder.AppendLine("windowTestSecondThreadClosed=" + SecondThreadClosed);
                builder.AppendLine("windowTestSecondThreadError=" + (SecondThreadError ?? string.Empty));
                builder.AppendLine("windowTestMainTitle=" + MainTitle);
                builder.AppendLine("windowTestOwnedTitle=" + OwnedTitle);
                builder.AppendLine("windowTestChildTitle=" + ChildTitle);
                builder.AppendLine("windowTestSecondTitle=" + SecondTitle);
                builder.AppendLine("windowTestSecondChildTitle=" + SecondChildTitle);
                builder.AppendLine("windowTestPostShutdownTitle=" + PostShutdownTitle);
                builder.AppendLine("windowTestMainHwnd=0x" + MainHwnd.ToInt64().ToString("X"));
                builder.AppendLine("windowTestOwnedHwnd=0x" + OwnedHwnd.ToInt64().ToString("X"));
                builder.AppendLine("windowTestChildHwnd=0x" + ChildHwnd.ToInt64().ToString("X"));
                builder.AppendLine("windowTestSecondThreadFormHwnd=0x" + SecondThreadFormHwnd.ToInt64().ToString("X"));
                builder.AppendLine("windowTestSecondThreadChildHwnd=0x" + SecondThreadChildHwnd.ToInt64().ToString("X"));
                return builder.ToString();
            }
        }

        private sealed class SecondStaThreadHost
        {
            private readonly ManualResetEvent _ready = new ManualResetEvent(false);
            private readonly ManualResetEvent _createChild = new ManualResetEvent(false);
            private readonly ManualResetEvent _finish = new ManualResetEvent(false);
            private Thread _thread;
            private Form _form;
            private Button _child;

            internal IntPtr FormHwnd;
            internal IntPtr ChildHwnd;
            internal bool Exited;
            internal string Error;

            internal void Start(string formTitle, string childTitle)
            {
                _thread = new Thread(delegate()
                {
                    try
                    {
                        _form = new Form
                        {
                            Text = formTitle,
                            StartPosition = FormStartPosition.Manual,
                            Location = new Point(220, 220),
                            Size = new Size(300, 180),
                            ShowInTaskbar = false
                        };
                        _form.Show();
                        FormHwnd = _form.Handle;
                        _ready.Set();

                        while (!_createChild.WaitOne(10))
                        {
                            Application.DoEvents();
                        }

                        _child = new Button
                        {
                            Text = childTitle,
                            Location = new Point(20, 20),
                            Size = new Size(220, 32)
                        };
                        _form.Controls.Add(_child);
                        ChildHwnd = _child.Handle;

                        while (!_finish.WaitOne(10))
                        {
                            Application.DoEvents();
                        }

                        if (_child != null)
                        {
                            _child.Dispose();
                            Application.DoEvents();
                            Thread.Sleep(50);
                        }

                        _form.Close();
                        Application.DoEvents();
                        Exited = true;
                    }
                    catch (Exception exception)
                    {
                        Error = exception.ToString();
                        _ready.Set();
                    }
                    finally
                    {
                        try
                        {
                            if (_form != null)
                            {
                                _form.Dispose();
                            }
                        }
                        catch
                        {
                            // O relatório de erro já pode ter sido preenchido.
                        }
                    }
                });

                _thread.IsBackground = true;
                _thread.Name = "IisDark.TestUI2";
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }

            internal bool WaitUntilReady(int timeoutMilliseconds)
            {
                return _ready.WaitOne(timeoutMilliseconds);
            }

            internal void CreateChild()
            {
                _createChild.Set();
            }

            internal bool CloseAndJoin(int timeoutMilliseconds)
            {
                _finish.Set();
                bool joined = _thread.Join(timeoutMilliseconds);
                _finish.Set();
                return joined;
            }
        }
    }
}
