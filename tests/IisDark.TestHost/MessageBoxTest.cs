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
    internal static class MessageBoxTest
    {
        private const uint WmClose = 0x0010;
        private const uint BmClick = 0x00F5;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

        internal static MessageBoxTestReport Run(string runId)
        {
            MessageBoxTestReport result = new MessageBoxTestReport();
            result.Ready = HookRuntime.WaitUntilReady(5000);
            string suffix = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId.Substring(0, Math.Min(8, runId.Length));
            string title = "IisDark TestHost MessageBox " + suffix;

            Thread worker = new Thread(delegate()
            {
                IntPtr dialog = IntPtr.Zero;
                try
                {
                    for (int i = 0; i < 100 && dialog == IntPtr.Zero; i++)
                    {
                        dialog = FindWindow("#32770", title);
                        if (dialog == IntPtr.Zero)
                        {
                            Thread.Sleep(50);
                        }
                    }

                    if (dialog == IntPtr.Zero)
                    {
                        result.Error = "MessageBox window not found.";
                        return;
                    }

                    result.Found = true;
                    // Dá tempo para o CBT instalar a subclasse, o tema dos filhos
                    // e o primeiro paint antes da captura.
                    Thread.Sleep(800);
                    dialog = FindWindow("#32770", title);
                    if (dialog == IntPtr.Zero)
                    {
                        result.Error = "MessageBox window disappeared before capture.";
                        return;
                    }

                    NativeRect rectangle;
                    if (!GetWindowRect(dialog, out rectangle))
                    {
                        result.Error = "GetWindowRect failed.";
                        return;
                    }

                    int width = rectangle.Right - rectangle.Left;
                    int height = rectangle.Bottom - rectangle.Top;
                    result.Width = width;
                    result.Height = height;
                    using (Bitmap bitmap = new Bitmap(width, height))
                    {
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            IntPtr hdc = graphics.GetHdc();
                            try
                            {
                                result.Captured = PrintWindow(dialog, hdc, 2);
                            }
                            finally
                            {
                                graphics.ReleaseHdc(hdc);
                            }
                        }

                        if (!result.Captured)
                        {
                            result.Error = "PrintWindow failed.";
                            return;
                        }

                        long bright = 0;
                        long samples = 0;
                        double sum = 0;
                        for (int y = 0; y < bitmap.Height; y++)
                        {
                            for (int x = 0; x < bitmap.Width; x++)
                            {
                                Color color = bitmap.GetPixel(x, y);
                                sum += (color.R + color.G + color.B) / 3.0;
                                if (color.R > 200 && color.G > 200 && color.B > 200)
                                {
                                    bright++;
                                }
                                samples++;
                            }
                        }

                        result.BrightFraction = samples == 0
                            ? "0"
                            : ((double)bright / samples).ToString("0.0000", CultureInfo.InvariantCulture);
                        result.MeanLuma = samples == 0
                            ? "0"
                            : (sum / samples).ToString("0.00", CultureInfo.InvariantCulture);

                        string screenshotPath = Environment.GetEnvironmentVariable(
                            "IISDARK_TESTHOST_MESSAGEBOX_SCREENSHOT");
                        if (!string.IsNullOrEmpty(screenshotPath))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
                            bitmap.Save(screenshotPath, ImageFormat.Png);
                            result.ScreenshotSaved = true;
                        }
                    }

                    IntPtr okButton = FindWindowEx(dialog, IntPtr.Zero, "Button", null);
                    if (okButton != IntPtr.Zero)
                    {
                        SendMessage(okButton, BmClick, IntPtr.Zero, IntPtr.Zero);
                        result.ButtonClicked = true;
                        Thread.Sleep(250);
                    }
                }
                catch (Exception exception)
                {
                    result.Error = exception.ToString();
                }
                finally
                {
                    if (dialog != IntPtr.Zero)
                    {
                        PostMessage(dialog, WmClose, IntPtr.Zero, IntPtr.Zero);
                    }
                }
            });
            worker.IsBackground = true;
            worker.Name = "IisDark.MessageBoxTest";
            worker.Start();

            try
            {
                result.Result = MessageBox.Show(
                    "Native MessageBox theme test. The text, background and button should be dark.",
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error).ToString();
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }

            worker.Join(2000);
            result.Shutdown = HookRuntime.Shutdown(5000);
            return result;
        }
    }

    internal sealed class MessageBoxTestReport
    {
        internal bool Ready;
        internal bool Found;
        internal bool Captured;
        internal bool ScreenshotSaved;
        internal bool ButtonClicked;
        internal int Width;
        internal int Height;
        internal string Result;
        internal string BrightFraction;
        internal string MeanLuma;
        internal string Error;
        internal bool Shutdown;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("messageBoxTestReady=" + Ready);
            builder.AppendLine("messageBoxTestFound=" + Found);
            builder.AppendLine("messageBoxTestCaptured=" + Captured);
            builder.AppendLine("messageBoxTestScreenshotSaved=" + ScreenshotSaved);
            builder.AppendLine("messageBoxTestButtonClicked=" + ButtonClicked);
            builder.AppendLine("messageBoxTestWidth=" + Width);
            builder.AppendLine("messageBoxTestHeight=" + Height);
            builder.AppendLine("messageBoxTestResult=" + (Result ?? string.Empty));
            builder.AppendLine("messageBoxTestBrightFraction=" + (BrightFraction ?? string.Empty));
            builder.AppendLine("messageBoxTestMeanLuma=" + (MeanLuma ?? string.Empty));
            builder.AppendLine("messageBoxTestError=" + (Error ?? string.Empty));
            builder.AppendLine("messageBoxTestShutdown=" + Shutdown);
            return builder.ToString();
        }
    }
}
