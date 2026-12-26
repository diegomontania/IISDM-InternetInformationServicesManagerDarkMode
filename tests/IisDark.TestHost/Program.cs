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
                bool runEarlyThreadTest = Array.IndexOf(args, "--early-thread-test") >= 0;
                bool runVisualTest = Array.IndexOf(args, "--visual-test") >= 0;
                bool runLifecycleTest = Array.IndexOf(args, "--lifecycle-test") >= 0;
                bool runThemeEngineTest = Array.IndexOf(args, "--theme-engine-test") >= 0;
                bool runComplexControlsTest = Array.IndexOf(args, "--complex-controls-test") >= 0;
                bool runStabilityStressTest = Array.IndexOf(args, "--stability-stress-test") >= 0;
                bool runColorResetTest = Array.IndexOf(args, "--color-reset-test") >= 0;
                bool runMessageBoxTest = Array.IndexOf(args, "--messagebox-test") >= 0;
                bool runScrollbarTest = Array.IndexOf(args, "--scrollbar-test") >= 0;
                bool runCommonDialogTest = Array.IndexOf(args, "--common-dialog-test") >= 0;
                bool runFontDialogTest = Array.IndexOf(args, "--font-dialog-test") >= 0;
                bool runFileDialogTest = Array.IndexOf(args, "--file-dialog-test") >= 0;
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

                EarlyThreadTestReport earlyReport = null;
                if (runEarlyThreadTest)
                {
                    earlyReport = RunEarlyThreadTest(runId);
                }

                VisualTestReport visualReport = null;
                if (runVisualTest)
                {
                    visualReport = RunVisualTest(runId);
                }

                LifecycleTestReport lifecycleReport = null;
                if (runLifecycleTest)
                {
                    lifecycleReport = LifecycleTest.Run(runId);
                }

                ThemeEngineTestReport themeEngineReport = null;
                if (runThemeEngineTest)
                {
                    themeEngineReport = ThemeEngineTest.Run(runId);
                }

                ComplexControlsTestReport complexControlsReport = null;
                if (runComplexControlsTest)
                {
                    complexControlsReport = ComplexControlsTest.Run(runId);
                }

                StabilityStressTestReport stabilityStressReport = null;
                if (runStabilityStressTest)
                {
                    stabilityStressReport = StabilityStressTest.Run(runId);
                }

                ColorResetTestReport colorResetReport = null;
                if (runColorResetTest)
                {
                    colorResetReport = ColorResetTest.Run();
                }

                MessageBoxTestReport messageBoxReport = null;
                if (runMessageBoxTest)
                {
                    messageBoxReport = MessageBoxTest.Run(runId);
                }

                ScrollBarTestReport scrollBarReport = null;
                if (runScrollbarTest)
                {
                    scrollBarReport = ScrollBarTest.Run(runId);
                }

                CommonDialogTestReport commonDialogReport = null;
                if (runCommonDialogTest || runFontDialogTest || runFileDialogTest)
                {
                    commonDialogReport = CommonDialogTest.Run(
                        runFileDialogTest ? "file" : (runFontDialogTest ? "font" : "color"));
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
                    report.AppendLine("earlyThreadTest=" + runEarlyThreadTest);
                    report.AppendLine("visualTest=" + runVisualTest);
                    report.AppendLine("lifecycleTest=" + runLifecycleTest);
                    report.AppendLine("themeEngineTest=" + runThemeEngineTest);
                    report.AppendLine("complexControlsTest=" + runComplexControlsTest);
                    report.AppendLine("stabilityStressTest=" + runStabilityStressTest);
                    report.AppendLine("colorResetTest=" + runColorResetTest);
                    report.AppendLine("messageBoxTest=" + runMessageBoxTest);
                    report.AppendLine("scrollBarTest=" + runScrollbarTest);
                    report.AppendLine("commonDialogTest=" + runCommonDialogTest);
                    report.AppendLine("fontDialogTest=" + runFontDialogTest);
                    report.AppendLine("fileDialogTest=" + runFileDialogTest);
                    if (windowReport != null)
                    {
                        report.Append(windowReport.ToReportText());
                    }
                    if (earlyReport != null)
                    {
                        report.Append(earlyReport.ToReportText());
                    }
                    if (visualReport != null)
                    {
                        report.Append(visualReport.ToReportText());
                    }
                    if (lifecycleReport != null)
                    {
                        report.Append(lifecycleReport.ToReportText());
                    }
                    if (themeEngineReport != null)
                    {
                        report.Append(themeEngineReport.ToReportText());
                    }
                    if (complexControlsReport != null)
                    {
                        report.Append(complexControlsReport.ToReportText());
                    }
                    if (stabilityStressReport != null)
                    {
                        report.Append(stabilityStressReport.ToReportText());
                    }
                    if (colorResetReport != null)
                    {
                        report.Append(colorResetReport.ToReportText());
                    }
                    if (messageBoxReport != null)
                    {
                        report.Append(messageBoxReport.ToReportText());
                    }
                    if (scrollBarReport != null)
                    {
                        report.Append(scrollBarReport.ToReportText());
                    }
                    if (commonDialogReport != null)
                    {
                        report.Append(commonDialogReport.ToReportText());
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

        private static VisualTestReport RunVisualTest(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            VisualTestReport result = new VisualTestReport
            {
                MainTitle = "IisDark Visual Main " + tag,
                DialogTitle = "IisDark Visual Dialog " + tag,
                Ready = HookRuntime.WaitUntilReady(5000)
            };

            Form main = null;
            Form dialog = null;
            System.Windows.Forms.Timer timer = null;
            try
            {
                main = new Form
                {
                    Text = result.MainTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(140, 120),
                    ClientSize = new Size(560, 360),
                    BackColor = SystemColors.Control
                };
                Panel header = new Panel
                {
                    Location = new Point(24, 20),
                    Size = new Size(512, 54),
                    BackColor = SystemColors.Control
                };
                Label title = new Label
                {
                    Text = "IisDark — prova visual da janela principal",
                    AutoSize = true,
                    Location = new Point(8, 10),
                    Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13f, FontStyle.Bold)
                };
                Label instructions = new Label
                {
                    Text = "Uma janela comum, um painel, um texto, uma caixa, uma lista e um botão.",
                    AutoSize = true,
                    Location = new Point(24, 96)
                };
                TextBox input = new TextBox
                {
                    Text = "Texto de exemplo",
                    Location = new Point(24, 128),
                    Width = 360
                };
                CheckBox check = new CheckBox
                {
                    Text = "Opção de exemplo",
                    AutoSize = true,
                    Location = new Point(24, 166)
                };
                Button open = new Button
                {
                    Text = "Abrir diálogo",
                    Location = new Point(24, 208),
                    Size = new Size(150, 32)
                };
                ListView list = new ListView
                {
                    View = View.Details,
                    Location = new Point(24, 252),
                    Size = new Size(512, 78),
                    FullRowSelect = true,
                    HeaderStyle = ColumnHeaderStyle.Nonclickable
                };
                list.Columns.Add("Coluna A", 180, HorizontalAlignment.Left);
                list.Columns.Add("Coluna B", 300, HorizontalAlignment.Left);
                list.Items.Add("Linha 1");
                list.Items.Add("Linha 2");
                header.Controls.Add(title);
                main.Controls.Add(header);
                main.Controls.Add(instructions);
                main.Controls.Add(input);
                main.Controls.Add(check);
                main.Controls.Add(open);
                main.Controls.Add(list);

                main.Shown += delegate
                {
                    result.MainHwnd = main.Handle;
                    result.MainBounds = main.Bounds;
                    result.MainClientBounds = main.RectangleToScreen(main.ClientRectangle);
                };
                main.Show();
                result.MainHwnd = main.Handle;
                result.MainBounds = main.Bounds;
                result.MainClientBounds = main.RectangleToScreen(main.ClientRectangle);
                PumpFor(900);
                result.ListBounds = list.Bounds;

                dialog = new Form
                {
                    Text = result.DialogTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(420, 270),
                    ClientSize = new Size(400, 220),
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false,
                    MinimizeBox = false,
                    ShowInTaskbar = false,
                    BackColor = SystemColors.Control
                };
                dialog.Owner = main;
                Label dialogLabel = new Label
                {
                    Text = "Diálogo representativo",
                    AutoSize = true,
                    Location = new Point(24, 24),
                    Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 11f, FontStyle.Bold)
                };
                Label dialogText = new Label
                {
                    Text = "Os mesmos pontos de criação e pintura valem para diálogos.",
                    AutoSize = true,
                    Location = new Point(24, 68)
                };
                Button ok = new Button
                {
                    Text = "OK",
                    Location = new Point(196, 156),
                    Size = new Size(80, 30),
                    DialogResult = DialogResult.OK
                };
                Button cancel = new Button
                {
                    Text = "Cancelar",
                    Location = new Point(286, 156),
                    Size = new Size(90, 30),
                    DialogResult = DialogResult.Cancel
                };
                dialog.Controls.Add(dialogLabel);
                dialog.Controls.Add(dialogText);
                dialog.Controls.Add(ok);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                dialog.Shown += delegate
                {
                    result.DialogHwnd = dialog.Handle;
                    result.DialogBounds = dialog.Bounds;
                    result.DialogClientBounds = dialog.RectangleToScreen(dialog.ClientRectangle);
                    result.DialogShown = true;
                };
                timer = new System.Windows.Forms.Timer
                {
                    Interval = 1700
                };
                timer.Tick += delegate
                {
                    timer.Stop();
                    dialog.Close();
                };
                timer.Start();
                dialog.ShowDialog(main);
                result.DialogClosed = true;
                timer.Dispose();
                timer = null;
                PumpFor(450);
                main.Close();
                PumpFor(300);
                result.MainClosed = true;
                result.Shutdown = HookRuntime.Shutdown(5000);
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
                return result;
            }
            finally
            {
                try
                {
                    if (timer != null) timer.Dispose();
                    if (dialog != null) dialog.Dispose();
                    if (main != null) main.Dispose();
                }
                catch
                {
                    // O relatório de erro já pode ter sido preenchido.
                }
            }
        }

        private static EarlyThreadTestReport RunEarlyThreadTest(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            EarlyThreadTestReport result = new EarlyThreadTestReport
            {
                Title = "IisDark Early " + tag,
                Ready = HookRuntime.WaitUntilReady(5000)
            };

            bool exited = false;
            string error = null;
            Thread thread = new Thread(delegate()
            {
                Form form = null;
                try
                {
                    form = new Form
                    {
                        Text = result.Title,
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(360, 120),
                        Size = new Size(260, 160),
                        ShowInTaskbar = false
                    };
                    form.Show();
                    DateTime until = DateTime.UtcNow.AddMilliseconds(1200);
                    while (DateTime.UtcNow < until)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }

                    form.Close();
                    Application.DoEvents();
                    exited = true;
                }
                catch (Exception exception)
                {
                    error = exception.ToString();
                }
                finally
                {
                    try
                    {
                        if (form != null)
                        {
                            form.Dispose();
                        }
                    }
                    catch
                    {
                        // O relatório de erro já pode ter sido preenchido.
                    }
                }
            });

            thread.IsBackground = true;
            thread.Name = "IisDark.TestEarlyUI";
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool joined = thread.Join(5000);
            result.ThreadExited = joined && exited;
            result.Error = error;
            PumpFor(300);
            result.Shutdown = HookRuntime.Shutdown(5000);
            return result;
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

        private sealed class EarlyThreadTestReport
        {
            internal string Title;
            internal bool Ready;
            internal bool ThreadExited;
            internal bool Shutdown;
            internal string Error;

            internal string ToReportText()
            {
                StringBuilder builder = new StringBuilder();
                builder.AppendLine("earlyTestTitle=" + Title);
                builder.AppendLine("earlyTestReady=" + Ready);
                builder.AppendLine("earlyTestThreadExited=" + ThreadExited);
                builder.AppendLine("earlyTestShutdown=" + Shutdown);
                builder.AppendLine("earlyTestError=" + (Error ?? string.Empty));
                return builder.ToString();
            }
        }

        private sealed class VisualTestReport
        {
            internal string MainTitle;
            internal string DialogTitle;
            internal IntPtr MainHwnd;
            internal IntPtr DialogHwnd;
            internal Rectangle MainBounds;
            internal Rectangle DialogBounds;
            internal Rectangle MainClientBounds;
            internal Rectangle DialogClientBounds;
            internal Rectangle ListBounds;
            internal bool Ready;
            internal bool DialogShown;
            internal bool DialogClosed;
            internal bool MainClosed;
            internal bool Shutdown;
            internal string Error;

            internal string ToReportText()
            {
                StringBuilder builder = new StringBuilder();
                builder.AppendLine("visualTestMainTitle=" + MainTitle);
                builder.AppendLine("visualTestDialogTitle=" + DialogTitle);
                builder.AppendLine("visualTestMainHwnd=" + MainHwnd);
                builder.AppendLine("visualTestDialogHwnd=" + DialogHwnd);
                builder.AppendLine("visualTestMainX=" + MainBounds.X);
                builder.AppendLine("visualTestMainY=" + MainBounds.Y);
                builder.AppendLine("visualTestMainWidth=" + MainBounds.Width);
                builder.AppendLine("visualTestMainHeight=" + MainBounds.Height);
                builder.AppendLine("visualTestDialogX=" + DialogBounds.X);
                builder.AppendLine("visualTestDialogY=" + DialogBounds.Y);
                builder.AppendLine("visualTestDialogWidth=" + DialogBounds.Width);
                builder.AppendLine("visualTestDialogHeight=" + DialogBounds.Height);
                builder.AppendLine("visualTestMainClientX=" + MainClientBounds.X);
                builder.AppendLine("visualTestMainClientY=" + MainClientBounds.Y);
                builder.AppendLine("visualTestMainClientWidth=" + MainClientBounds.Width);
                builder.AppendLine("visualTestMainClientHeight=" + MainClientBounds.Height);
                builder.AppendLine("visualTestDialogClientX=" + DialogClientBounds.X);
                builder.AppendLine("visualTestDialogClientY=" + DialogClientBounds.Y);
                builder.AppendLine("visualTestDialogClientWidth=" + DialogClientBounds.Width);
                builder.AppendLine("visualTestDialogClientHeight=" + DialogClientBounds.Height);
                builder.AppendLine("visualTestListX=" + ListBounds.X);
                builder.AppendLine("visualTestListY=" + ListBounds.Y);
                builder.AppendLine("visualTestListWidth=" + ListBounds.Width);
                builder.AppendLine("visualTestListHeight=" + ListBounds.Height);
                builder.AppendLine("visualTestReady=" + Ready);
                builder.AppendLine("visualTestDialogShown=" + DialogShown);
                builder.AppendLine("visualTestDialogClosed=" + DialogClosed);
                builder.AppendLine("visualTestMainClosed=" + MainClosed);
                builder.AppendLine("visualTestShutdown=" + Shutdown);
                builder.AppendLine("visualTestError=" + (Error ?? string.Empty));
                return builder.ToString();
            }
        }
    }
}
