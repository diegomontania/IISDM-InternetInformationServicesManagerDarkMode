using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal static class StabilityStressTest
    {
        private const int WarmupCycles = 3;
        private const int MainCycles = 18;
        private const int ModalCycles = 3;
        private const int ThreadCount = 4;
        private const int FormsPerThread = 2;

        [DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr process, uint flags);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        private static int _formsCreated;
        private static int _formsClosed;
        private static int _modalForms;
        private static int _threadsCompleted;
        private static int _threadFormsClosed;
        private static int _resizes;
        private static int _maximizes;
        private static int _dynamicControls;
        private static readonly ConcurrentQueue<string> _threadErrors = new ConcurrentQueue<string>();

        internal static StabilityStressTestReport Run(string runId)
        {
            StabilityStressTestReport result = new StabilityStressTestReport();
            try
            {
                Application.EnableVisualStyles();
                result.Ready = HookRuntime.WaitUntilReady(5000);

                RunMainCycles(WarmupCycles, 0);
                PumpFor(200);
                CollectGarbage();
                CaptureResources(
                    out result.HandlesBefore,
                    out result.GdiBefore,
                    out result.UserBefore);

                for (int i = WarmupCycles; i < MainCycles; i++)
                {
                    RunMainCycles(1, i);
                }

                for (int i = 0; i < ModalCycles; i++)
                {
                    RunModalCycle(i);
                }

                RunThreadCycles();
                PumpFor(250);
                CollectGarbage();
                CaptureResources(
                    out result.HandlesAfter,
                    out result.GdiAfter,
                    out result.UserAfter);

                result.FormsCreated = _formsCreated;
                result.FormsClosed = _formsClosed;
                result.ModalForms = _modalForms;
                result.ThreadsCompleted = _threadsCompleted;
                result.ThreadFormsClosed = _threadFormsClosed;
                result.Resizes = _resizes;
                result.Maximizes = _maximizes;
                result.DynamicControls = _dynamicControls;
                result.ThreadErrorCount = _threadErrors.Count;
                foreach (string error in _threadErrors)
                {
                    if (result.Error.Length == 0)
                    {
                        result.Error = error;
                    }
                }

                result.Shutdown = HookRuntime.Shutdown(5000);
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }

            return result;
        }

        private static void RunMainCycles(int count, int firstIndex)
        {
            for (int index = 0; index < count; index++)
            {
                int number = firstIndex + index;
                Form form = null;
                try
                {
                    form = new Form
                    {
                        Text = "IisDark Stress " + number.ToString(CultureInfo.InvariantCulture),
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(60 + (number % 5) * 20, 60 + (number % 5) * 15),
                        ClientSize = new Size(620, 380),
                        BackColor = SystemColors.Control
                    };
                    form.Controls.Add(new Label
                    {
                        Text = "Estresse de tema",
                        AutoSize = true,
                        Location = new Point(16, 16)
                    });
                    form.Controls.Add(new Button
                    {
                        Text = "Botão",
                        Location = new Point(16, 50),
                        Size = new Size(100, 28)
                    });
                    form.Controls.Add(new TextBox
                    {
                        Text = "texto",
                        Location = new Point(16, 90),
                        Size = new Size(180, 24)
                    });
                    form.Controls.Add(new CheckBox
                    {
                        Text = "Marcado",
                        AutoSize = true,
                        Checked = true,
                        Location = new Point(16, 124)
                    });
                    form.Show();
                    _formsCreated++;
                    PumpFor(35);

                    if (number >= WarmupCycles)
                    {
                        for (int resize = 0; resize < 3; resize++)
                        {
                            form.Size = new Size(640 + resize * 25, 400 + resize * 15);
                            _resizes++;
                            PumpFor(12);
                        }

                        form.WindowState = FormWindowState.Maximized;
                        _maximizes++;
                        PumpFor(20);
                        form.WindowState = FormWindowState.Normal;
                        PumpFor(15);

                        Button temporary = new Button
                        {
                            Text = "Temporário",
                            Location = new Point(260, 50),
                            Size = new Size(100, 28)
                        };
                        form.Controls.Add(temporary);
                        _dynamicControls++;
                        PumpFor(20);
                        form.Controls.Remove(temporary);
                        temporary.Dispose();
                        PumpFor(20);
                    }

                    form.Close();
                    form.Dispose();
                    _formsClosed++;
                    Application.DoEvents();
                }
                catch (Exception exception)
                {
                    resultError(exception);
                    if (form != null)
                    {
                        try { form.Dispose(); } catch { }
                    }
                }
            }
        }

        private static void RunModalCycle(int index)
        {
            Form dialog = new Form
            {
                Text = "IisDark Modal Stress " + index.ToString(CultureInfo.InvariantCulture),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(120 + index * 20, 120 + index * 20),
                ClientSize = new Size(420, 220)
            };
            dialog.Controls.Add(new Label
            {
                Text = "Diálogo modal de estresse",
                AutoSize = true,
                Location = new Point(16, 16)
            });
            using (System.Windows.Forms.Timer timer =
                new System.Windows.Forms.Timer { Interval = 80 })
            {
                timer.Tick += delegate
                {
                    timer.Stop();
                    try { dialog.Close(); } catch { }
                };
                dialog.Shown += delegate { timer.Start(); };
                _formsCreated++;
                DialogResult modalResult = dialog.ShowDialog();
                _modalForms++;
                dialog.Dispose();
                _formsClosed++;
                if (modalResult == DialogResult.None)
                {
                    _threadErrors.Enqueue("Modal cycle returned no dialog result.");
                }
            }
        }

        private static void RunThreadCycles()
        {
            Thread[] threads = new Thread[ThreadCount];
            for (int index = 0; index < threads.Length; index++)
            {
                int threadNumber = index;
                Thread thread = new Thread(delegate()
                {
                    try
                    {
                        for (int iteration = 0; iteration < FormsPerThread; iteration++)
                        {
                            using (Form form = new Form
                            {
                                Text = "IisDark Threaded " + threadNumber + "-" + iteration,
                                StartPosition = FormStartPosition.Manual,
                                Location = new Point(40 + threadNumber * 30, 40 + iteration * 30),
                                ClientSize = new Size(260, 180)
                            })
                            {
                                form.Controls.Add(new Label
                                {
                                    Text = "Thread " + threadNumber + "/" + iteration,
                                    AutoSize = true,
                                    Location = new Point(12, 12)
                                });
                                form.Controls.Add(new CheckBox
                                {
                                    Text = "Ativo",
                                    AutoSize = true,
                                    Checked = true,
                                    Location = new Point(12, 40)
                                });
                                form.Show();
                                Interlocked.Increment(ref _formsCreated);
                                for (int pump = 0; pump < 12; pump++)
                                {
                                    Application.DoEvents();
                                    Thread.Sleep(5);
                                }

                                form.Close();
                                form.Dispose();
                                Interlocked.Increment(ref _formsClosed);
                                Interlocked.Increment(ref _threadFormsClosed);
                            }
                        }

                        Interlocked.Increment(ref _threadsCompleted);
                    }
                    catch (Exception exception)
                    {
                        _threadErrors.Enqueue(exception.ToString());
                    }
                });
                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                threads[index] = thread;
                thread.Start();
            }

            foreach (Thread thread in threads)
            {
                if (!thread.Join(10000))
                {
                    _threadErrors.Enqueue("A threaded window did not terminate within 10 seconds.");
                }
            }
        }

        private static void ThreadErrorsEnqueue(string value)
        {
            _threadErrors.Enqueue(value);
        }

        private static void CaptureResources(out int handles, out int gdi, out int user)
        {
            Process process = Process.GetCurrentProcess();
            process.Refresh();
            handles = process.HandleCount;
            gdi = checked((int)GetGuiResources(GetCurrentProcess(), 0));
            user = checked((int)GetGuiResources(GetCurrentProcess(), 1));
        }

        private static void CollectGarbage()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Application.DoEvents();
        }

        private static void resultError(Exception exception)
        {
            ThreadErrorsEnqueue(exception.ToString());
        }

        private static void PumpFor(int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }
    }

    internal sealed class StabilityStressTestReport
    {
        internal bool Ready;
        internal bool Shutdown;
        internal string Error = string.Empty;
        internal int FormsCreated;
        internal int FormsClosed;
        internal int ModalForms;
        internal int ThreadsCompleted;
        internal int ThreadFormsClosed;
        internal int Resizes;
        internal int Maximizes;
        internal int DynamicControls;
        internal int ThreadErrorCount;
        internal int HandlesBefore;
        internal int HandlesAfter;
        internal int GdiBefore;
        internal int GdiAfter;
        internal int UserBefore;
        internal int UserAfter;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("stabilityTest=True");
            builder.AppendLine("stabilityTestReady=" + Ready);
            builder.AppendLine("stabilityTestShutdown=" + Shutdown);
            builder.AppendLine("stabilityTestError=" + (Error ?? string.Empty));
            builder.AppendLine("stabilityTestFormsCreated=" + FormsCreated);
            builder.AppendLine("stabilityTestFormsClosed=" + FormsClosed);
            builder.AppendLine("stabilityTestModalForms=" + ModalForms);
            builder.AppendLine("stabilityTestThreadsCompleted=" + ThreadsCompleted);
            builder.AppendLine("stabilityTestThreadFormsClosed=" + ThreadFormsClosed);
            builder.AppendLine("stabilityTestResizes=" + Resizes);
            builder.AppendLine("stabilityTestMaximizes=" + Maximizes);
            builder.AppendLine("stabilityTestDynamicControls=" + DynamicControls);
            builder.AppendLine("stabilityTestThreadErrorCount=" + ThreadErrorCount);
            builder.AppendLine("stabilityTestHandlesBefore=" + HandlesBefore);
            builder.AppendLine("stabilityTestHandlesAfter=" + HandlesAfter);
            builder.AppendLine("stabilityTestGdiBefore=" + GdiBefore);
            builder.AppendLine("stabilityTestGdiAfter=" + GdiAfter);
            builder.AppendLine("stabilityTestUserBefore=" + UserBefore);
            builder.AppendLine("stabilityTestUserAfter=" + UserAfter);
            return builder.ToString();
        }
    }
}
