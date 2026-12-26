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
    internal static class CommonDialogTest
    {
        private const uint WmClose = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        private delegate bool EnumChildWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumChildWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowDarkModeForWindow(
            IntPtr hwnd,
            [MarshalAs(UnmanagedType.Bool)] bool allow);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr updateRect, IntPtr updateRegion, uint flags);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        internal static CommonDialogTestReport Run(string kind)
        {
            CommonDialogTestReport result = new CommonDialogTestReport();
            result.Kind = kind ?? "color";
            result.Experiment = Environment.GetEnvironmentVariable("IISDARK_COMMONDIALOG_EXPERIMENT") ?? string.Empty;
            result.Ready = HookRuntime.WaitUntilReady(5000);
            uint processId = GetCurrentProcessId();

            Thread worker = new Thread(delegate()
            {
                IntPtr dialog = IntPtr.Zero;
                try
                {
                    for (int i = 0; i < 120 && dialog == IntPtr.Zero; i++)
                    {
                        dialog = FindDialog(processId, true, out result.DialogTitle, out result.DialogClass);
                        if (dialog == IntPtr.Zero)
                        {
                            Thread.Sleep(50);
                        }
                    }

                    if (dialog == IntPtr.Zero)
                    {
                        result.Error = "Common dialog window not found.";
                        return;
                    }

                    result.Found = true;
                    result.Children = DescribeChildren(dialog);
                    Thread.Sleep(1000);
                    dialog = FindDialog(
                        processId,
                        result.DialogClass == "#32770",
                        out result.DialogTitle,
                        out result.DialogClass);
                    if (dialog == IntPtr.Zero)
                    {
                        result.Error = "Common dialog window disappeared before capture.";
                        return;
                    }

                    ApplyExperiment(dialog);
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
                            "IISDARK_TESTHOST_COMMONDIALOG_SCREENSHOT");
                        if (!string.IsNullOrEmpty(screenshotPath))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
                            bitmap.Save(screenshotPath, ImageFormat.Png);
                            result.ScreenshotSaved = true;
                        }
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
            worker.Name = "IisDark.CommonDialogTest";
            worker.Start();
            Thread watchdog = new Thread(delegate()
            {
                Thread.Sleep(10000);
                string title;
                string className;
                IntPtr dialog = FindDialog(processId, false, out title, out className);
                if (dialog != IntPtr.Zero)
                {
                    PostMessage(dialog, WmClose, IntPtr.Zero, IntPtr.Zero);
                }
            });
            watchdog.IsBackground = true;
            watchdog.Name = "IisDark.CommonDialogWatchdog";
            watchdog.Start();

            try
            {
                if (string.Equals(result.Kind, "font", StringComparison.OrdinalIgnoreCase))
                {
                    using (FontDialog dialog = new FontDialog())
                    {
                        dialog.ShowEffects = true;
                        DialogResult dialogResult = dialog.ShowDialog();
                        result.DialogResult = dialogResult.ToString();
                    }
                }
                else if (string.Equals(result.Kind, "file", StringComparison.OrdinalIgnoreCase))
                {
                    if (result.Experiment.IndexOf("pam-allow", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result.AppliedPreferredAppMode = SetPreferredAppMode(1);
                    }
                    else if (result.Experiment.IndexOf("pam-default", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result.AppliedPreferredAppMode = SetPreferredAppMode(0);
                    }

                    using (OpenFileDialog dialog = new OpenFileDialog())
                    {
                        dialog.Title = "IisDark Open File";
                        dialog.CheckFileExists = false;
                        DialogResult dialogResult = dialog.ShowDialog();
                        result.DialogResult = dialogResult.ToString();
                    }
                }
                else
                {
                    using (ColorDialog dialog = new ColorDialog())
                    {
                        dialog.FullOpen = true;
                        DialogResult dialogResult = dialog.ShowDialog();
                        result.DialogResult = dialogResult.ToString();
                    }
                }
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }

            worker.Join(2000);
            result.Shutdown = HookRuntime.Shutdown(5000);
            return result;
        }

        private static void ApplyExperiment(IntPtr dialog)
        {
            try
            {
                string experiment = Environment.GetEnvironmentVariable("IISDARK_COMMONDIALOG_EXPERIMENT") ?? string.Empty;
                if (experiment.Length == 0)
                {
                    return;
                }

                bool changed = false;
                if (experiment.IndexOf("root-theme", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SetWindowTheme(dialog, "DarkMode_Explorer", null);
                    changed = true;
                }

                bool childTheme = experiment.IndexOf("child-theme", StringComparison.OrdinalIgnoreCase) >= 0;
                bool childItemsView = experiment.IndexOf("child-itemsview", StringComparison.OrdinalIgnoreCase) >= 0;
                bool childAll = experiment.IndexOf("child-all", StringComparison.OrdinalIgnoreCase) >= 0;
                if (childTheme || childItemsView || childAll)
                {
                    EnumChildWindows(
                        dialog,
                        delegate(IntPtr child, IntPtr lParam)
                        {
                            StringBuilder className = new StringBuilder(128);
                            GetClassName(child, className, className.Capacity);
                            string name = className.ToString();
                            bool target = childAll
                                || string.Equals(name, "DirectUIHWND", StringComparison.Ordinal)
                                || string.Equals(name, "DUIViewWndClassName", StringComparison.Ordinal)
                                || string.Equals(name, "NamespaceTreeControl", StringComparison.Ordinal)
                                || string.Equals(name, "SysTreeView32", StringComparison.Ordinal)
                                || string.Equals(name, "SHELLDLL_DefView", StringComparison.Ordinal);
                            if (target)
                            {
                                AllowDarkModeForWindow(child, true);
                                SetWindowTheme(
                                    child,
                                    childItemsView && !childTheme && !childAll
                                        ? "DarkMode_ItemsView"
                                        : "DarkMode_Explorer",
                                    null);
                            }

                            return true;
                        },
                        IntPtr.Zero);
                    changed = true;
                }

                if (changed)
                {
                    RedrawWindow(dialog, IntPtr.Zero, IntPtr.Zero, 0x0585);
                    Thread.Sleep(250);
                }
            }
            catch
            {
                // O experimento de tema não pode impedir a captura do diálogo.
            }
        }

        private static IntPtr FindDialog(
            uint processId,
            bool requireDialogClass,
            out string title,
            out string classNameValue)
        {
            IntPtr found = IntPtr.Zero;
            string foundTitle = string.Empty;
            string foundClass = string.Empty;
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                uint windowProcessId;
                GetWindowThreadProcessId(hwnd, out windowProcessId);
                if (windowProcessId != processId || !IsWindowVisible(hwnd))
                {
                    return true;
                }

                StringBuilder className = new StringBuilder(64);
                GetClassName(hwnd, className, className.Capacity);
                if (requireDialogClass && className.ToString() != "#32770")
                {
                    return true;
                }

                StringBuilder windowTitle = new StringBuilder(256);
                GetWindowText(hwnd, windowTitle, windowTitle.Capacity);
                found = hwnd;
                foundTitle = windowTitle.ToString();
                foundClass = className.ToString();
                return false;
            }, IntPtr.Zero);
            title = foundTitle;
            classNameValue = foundClass;
            return found;
        }

        private static string DescribeChildren(IntPtr dialog)
        {
            StringBuilder result = new StringBuilder();
            EnumChildWindows(
                dialog,
                delegate(IntPtr hwnd, IntPtr lParam)
                {
                    StringBuilder className = new StringBuilder(64);
                    GetClassName(hwnd, className, className.Capacity);
                    StringBuilder text = new StringBuilder(128);
                    GetWindowText(hwnd, text, text.Capacity);
                    result.Append(className);
                    if (text.Length > 0)
                    {
                        result.Append('[').Append(text).Append(']');
                    }
                    result.Append(';');
                    return true;
                },
                IntPtr.Zero);
            return result.ToString();
        }
    }

    internal sealed class CommonDialogTestReport
    {
        internal bool Ready;
        internal string Kind;
        internal string Experiment;
        internal int AppliedPreferredAppMode;
        internal bool Found;
        internal bool Captured;
        internal bool ScreenshotSaved;
        internal int Width;
        internal int Height;
        internal string DialogTitle;
        internal string DialogClass;
        internal string Children;
        internal string DialogResult;
        internal string BrightFraction;
        internal string MeanLuma;
        internal string Error;
        internal bool Shutdown;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("commonDialogTestKind=" + (Kind ?? string.Empty));
            builder.AppendLine("commonDialogTestExperiment=" + (Experiment ?? string.Empty));
            builder.AppendLine("commonDialogTestAppliedPreferredAppMode=" + AppliedPreferredAppMode);
            builder.AppendLine("commonDialogTestReady=" + Ready);
            builder.AppendLine("commonDialogTestFound=" + Found);
            builder.AppendLine("commonDialogTestCaptured=" + Captured);
            builder.AppendLine("commonDialogTestScreenshotSaved=" + ScreenshotSaved);
            builder.AppendLine("commonDialogTestWidth=" + Width);
            builder.AppendLine("commonDialogTestHeight=" + Height);
            builder.AppendLine("commonDialogTestTitle=" + (DialogTitle ?? string.Empty));
            builder.AppendLine("commonDialogTestClass=" + (DialogClass ?? string.Empty));
            builder.AppendLine("commonDialogTestChildren=" + (Children ?? string.Empty));
            builder.AppendLine("commonDialogTestResult=" + (DialogResult ?? string.Empty));
            builder.AppendLine("commonDialogTestBrightFraction=" + (BrightFraction ?? string.Empty));
            builder.AppendLine("commonDialogTestMeanLuma=" + (MeanLuma ?? string.Empty));
            builder.AppendLine("commonDialogTestError=" + (Error ?? string.Empty));
            builder.AppendLine("commonDialogTestShutdown=" + Shutdown);
            return builder.ToString();
        }
    }
}
