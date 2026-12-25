using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal static class ScrollBarTest
    {
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        internal static ScrollBarTestReport Run(string runId)
        {
            ScrollBarTestReport result = new ScrollBarTestReport();
            Form form = null;
            try
            {
                result.Ready = HookRuntime.WaitUntilReady(5000);
                result.PreferredAppModePrevious = SetPreferredAppMode(2);
                form = new Form();
                form.Text = "IisDark ScrollBar Test " + (runId ?? string.Empty);
                form.ClientSize = new Size(540, 300);
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(80, 80);

                VScrollBar scrollBar = new VScrollBar
                {
                    Location = new Point(20, 20),
                    Size = new Size(20, 200),
                    Minimum = 0,
                    Maximum = 100,
                    Value = 30,
                    LargeChange = 10
                };
                TreeView tree = new TreeView
                {
                    Location = new Point(60, 20),
                    Size = new Size(220, 200)
                };
                for (int i = 0; i < 80; i++)
                {
                    tree.Nodes.Add("Node " + i.ToString(CultureInfo.InvariantCulture));
                }

                DataGridView grid = new DataGridView
                {
                    Location = new Point(300, 20),
                    Size = new Size(210, 200)
                };
                grid.Columns.Add("Name", "Name");
                grid.Columns.Add("Value", "Value");
                for (int i = 0; i < 80; i++)
                {
                    grid.Rows.Add("Row " + i.ToString(CultureInfo.InvariantCulture), i.ToString(CultureInfo.InvariantCulture));
                }

                form.Controls.Add(scrollBar);
                form.Controls.Add(tree);
                form.Controls.Add(grid);
                form.Show();
                PumpFor(1200);
                form.Refresh();
                Application.DoEvents();

                result.Width = form.Width;
                result.Height = form.Height;
                using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    result.ScrollBarMeanLuma = MeanLumaInControl(bitmap, form, scrollBar);
                    result.TreeWidth = tree.Width;
                    result.TreeHeight = tree.Height;

                    string screenshotPath = Environment.GetEnvironmentVariable(
                        "IISDARK_TESTHOST_SCROLLBAR_SCREENSHOT");
                    if (!string.IsNullOrEmpty(screenshotPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
                        bitmap.Save(screenshotPath, ImageFormat.Png);
                        result.ScreenshotSaved = true;
                    }
                }

                // PrintWindow também é usado para avaliar os filhos nativos (scrollbar
                // embutida de TreeView/DataGridView), que DrawToBitmap não desenha.
                string printPath = Environment.GetEnvironmentVariable(
                    "IISDARK_TESTHOST_SCROLLBAR_PRINTWINDOW");
                if (!string.IsNullOrEmpty(printPath))
                {
                    using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                    {
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            IntPtr hdc = graphics.GetHdc();
                            try
                            {
                                result.PrintWindowCaptured = PrintWindow(form.Handle, hdc, 2);
                            }
                            finally
                            {
                                graphics.ReleaseHdc(hdc);
                            }
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(printPath));
                        bitmap.Save(printPath, ImageFormat.Png);
                    }
                }

                form.Close();
                result.MainClosed = true;
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }
            finally
            {
                if (form != null)
                {
                    try
                    {
                        form.Dispose();
                    }
                    catch
                    {
                    }
                }
                try
                {
                    result.Shutdown = HookRuntime.Shutdown(5000);
                }
                catch
                {
                }
            }

            return result;
        }

        private static string MeanLumaInControl(Bitmap bitmap, Form form, Control control)
        {
            Point origin = control.PointToScreen(Point.Empty);
            int left = Math.Max(0, origin.X - form.Left);
            int top = Math.Max(0, origin.Y - form.Top);
            int right = Math.Min(bitmap.Width, left + control.Width);
            int bottom = Math.Min(bitmap.Height, top + control.Height);
            double sum = 0;
            long samples = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    Color color = bitmap.GetPixel(x, y);
                    sum += (color.R + color.G + color.B) / 3.0;
                    samples++;
                }
            }
            return samples == 0
                ? "0"
                : (sum / samples).ToString("0.00", CultureInfo.InvariantCulture);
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
    }

    internal sealed class ScrollBarTestReport
    {
        internal bool Ready;
        internal bool MainClosed;
        internal bool Shutdown;
        internal bool ScreenshotSaved;
        internal bool PrintWindowCaptured;
        internal int Width;
        internal int Height;
        internal int TreeWidth;
        internal int TreeHeight;
        internal string ScrollBarMeanLuma;
        internal int PreferredAppModePrevious;
        internal string Error;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("scrollBarTestReady=" + Ready);
            builder.AppendLine("scrollBarTestMainClosed=" + MainClosed);
            builder.AppendLine("scrollBarTestShutdown=" + Shutdown);
            builder.AppendLine("scrollBarTestScreenshotSaved=" + ScreenshotSaved);
            builder.AppendLine("scrollBarTestPrintWindowCaptured=" + PrintWindowCaptured);
            builder.AppendLine("scrollBarTestWidth=" + Width);
            builder.AppendLine("scrollBarTestHeight=" + Height);
            builder.AppendLine("scrollBarTestTreeWidth=" + TreeWidth);
            builder.AppendLine("scrollBarTestTreeHeight=" + TreeHeight);
            builder.AppendLine("scrollBarTestScrollBarMeanLuma=" + (ScrollBarMeanLuma ?? string.Empty));
            builder.AppendLine("scrollBarTestPreferredAppModePrevious=" + PreferredAppModePrevious);
            builder.AppendLine("scrollBarTestError=" + (Error ?? string.Empty));
            return builder.ToString();
        }
    }
}
