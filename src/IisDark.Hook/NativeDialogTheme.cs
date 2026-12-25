using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal static class NativeDialogTheme
    {
        private const uint WmPaint = 0x000F;
        private const uint WmEraseBkgnd = 0x0014;
        private const uint WmShowWindow = 0x0018;
        private const uint WmPrint = 0x0317;
        private const uint WmPrintClient = 0x0318;
        private const uint WmCtlColorBtn = 0x0135;
        private const uint WmCtlColorDlg = 0x0136;
        private const uint WmCtlColorStatic = 0x0138;
        private const uint WmCtlColorEdit = 0x0133;
        private const uint WmCtlColorListBox = 0x0134;
        private const uint WmInitDialog = 0x0110;
        private const uint WmThemeChanged = 0x031A;
        private const uint WmNcDestroy = 0x0082;
        private const uint WmGetFont = 0x0031;
        private const int GwlStyle = -16;
        private const int ButtonTypeMask = 0x000F;
        private const int DefaultPushButton = 0x0001;

        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpFrameChanged = 0x0020;
        private const int RgnDiff = 4;

        private static readonly UIntPtr SubclassId = new UIntPtr(0x49444E44u);
        private static readonly UIntPtr ButtonSubclassId = new UIntPtr(0x49444E42u);
        private static readonly NativeWindowApi.SubclassProc SharedSubclassProc =
            new NativeWindowApi.SubclassProc(SubclassCallback);
        private static readonly NativeWindowApi.SubclassProc SharedButtonSubclassProc =
            new NativeWindowApi.SubclassProc(ButtonSubclassCallback);
        private static readonly object StateGate = new object();
        private static readonly Dictionary<IntPtr, byte> Attached = new Dictionary<IntPtr, byte>();
        private static readonly Dictionary<IntPtr, byte> ButtonAttached =
            new Dictionary<IntPtr, byte>();
        private static int _preferredModeInitialized;

        [ThreadStatic]
        private static bool _insideChildTheme;

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowDarkModeForWindow(
            IntPtr hwnd,
            [MarshalAs(UnmanagedType.Bool)] bool allow);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(uint color);

        [DllImport("gdi32.dll")]
        private static extern uint SetTextColor(IntPtr hdc, uint color);

        [DllImport("gdi32.dll")]
        private static extern uint SetBkColor(IntPtr hdc, uint color);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("gdi32.dll")]
        private static extern int CombineRgn(IntPtr destination, IntPtr first, IntPtr second, int mode);

        [DllImport("gdi32.dll")]
        private static extern int FillRgn(IntPtr hdc, IntPtr region, IntPtr brush);

        [DllImport("user32.dll")]
        private static extern int FillRect(IntPtr hdc, ref NativeRect rectangle, IntPtr brush);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern int MapWindowPoints(
            IntPtr from,
            IntPtr to,
            ref NativeRect rectangle,
            uint count);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(
            IntPtr parent,
            NativeWindowApi.EnumWindowsProc callback,
            IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int count);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr hwnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rectangle, bool erase);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hwnd,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        private static IntPtr _backgroundBrush;

        internal static void InitializeProcess()
        {
            if (Interlocked.Exchange(ref _preferredModeInitialized, 1) != 0)
            {
                return;
            }

            try
            {
                // API não documentada do uxtheme (ordinal 135). Precisa ser
                // chamada antes da criação das janelas para habilitar os
                // temas DarkMode_* dos controles nativos do processo.
                SetPreferredAppMode(2);
            }
            catch
            {
                // Em builds sem o ordinal os controles nativos ficam como estão.
            }
        }

        internal static void TryAttach(IntPtr hwnd, string className)
        {
            if (hwnd == IntPtr.Zero
                || !string.Equals(className, "#32770", StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                lock (StateGate)
                {
                    byte ignored;
                    if (Attached.TryGetValue(hwnd, out ignored))
                    {
                        return;
                    }
                }

                if (!NativeWindowApi.SetWindowSubclass(
                    hwnd,
                    SharedSubclassProc,
                    SubclassId,
                    UIntPtr.Zero))
                {
                    return;
                }

                lock (StateGate)
                {
                    Attached[hwnd] = 0;
                }

                try
                {
                    AllowDarkModeForWindow(hwnd, true);
                }
                catch
                {
                }

                ApplyDialogFrame(hwnd);
            }
            catch
            {
                // O tema de diálogos nativos não pode impedir a abertura do diálogo.
            }
        }

        private static IntPtr SubclassCallback(
            IntPtr hwnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam,
            UIntPtr idSubclass,
            UIntPtr refData)
        {
            try
            {
                switch (message)
                {
                    case WmEraseBkgnd:
                    {
                        IntPtr backBrush = GetBackgroundBrush();
                        NativeRect client;
                        if (backBrush != IntPtr.Zero && GetClientRect(hwnd, out client))
                        {
                            FillRect(wParam, ref client, backBrush);
                            return new IntPtr(1);
                        }
                        break;
                    }

                    case WmCtlColorDlg:
                        SetBkColor(wParam, ToColorRef(ThemePalette.Background));
                        return GetBackgroundBrush();

                    case WmCtlColorStatic:
                    case WmCtlColorBtn:
                    case WmCtlColorEdit:
                    case WmCtlColorListBox:
                        SetTextColor(wParam, ToColorRef(ThemePalette.Text));
                        SetBkColor(wParam, ToColorRef(ThemePalette.Background));
                        return GetBackgroundBrush();

                    case WmInitDialog:
                    case WmShowWindow:
                    case WmThemeChanged:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        ApplyDialogFrame(hwnd);
                        ApplyChildThemes(hwnd);
                        return result;
                    }

                    case WmPaint:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        PaintDialogBackground(hwnd, IntPtr.Zero, 0, 0);
                        ApplyChildThemes(hwnd);
                        return result;
                    }

                    case WmPrint:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        int offsetX;
                        int offsetY;
                        GetClientOffset(hwnd, out offsetX, out offsetY);
                        PaintDialogBackground(hwnd, wParam, offsetX, offsetY);
                        return result;
                    }

                    case WmPrintClient:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        PaintDialogBackground(hwnd, wParam, 0, 0);
                        return result;
                    }

                    case WmNcDestroy:
                        lock (StateGate)
                        {
                            Attached.Remove(hwnd);
                        }
                        NativeWindowApi.RemoveWindowSubclass(hwnd, SharedSubclassProc, SubclassId);
                        break;
                }
            }
            catch
            {
                // Subclasse de pintura não pode propagar exceção para o diálogo.
            }

            return NativeWindowApi.DefSubclassProc(hwnd, message, wParam, lParam);
        }

        private static void ApplyDialogFrame(IntPtr hwnd)
        {
            try
            {
                int enabled = 1;
                int result = NativeWindowApi.DwmSetWindowAttribute(
                    hwnd,
                    DwmwaUseImmersiveDarkMode,
                    ref enabled,
                    4);
                if (result != 0)
                {
                    NativeWindowApi.DwmSetWindowAttribute(
                        hwnd,
                        DwmwaUseImmersiveDarkModeBefore20H1,
                        ref enabled,
                        4);
                }

                SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    0,
                    0,
                    0,
                    0,
                    SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
                InvalidateRect(hwnd, IntPtr.Zero, true);
            }
            catch
            {
            }
        }

        private static void ApplyChildThemes(IntPtr hwnd)
        {
            if (_insideChildTheme)
            {
                return;
            }

            _insideChildTheme = true;
            try
            {
                EnumChildWindows(hwnd, ApplyChildTheme, IntPtr.Zero);
            }
            catch
            {
            }
            finally
            {
                _insideChildTheme = false;
            }
        }

        private static bool ApplyChildTheme(IntPtr child, IntPtr lParam)
        {
            try
            {
                if (!IsWindowVisible(child))
                {
                    return true;
                }

                StringBuilder className = new StringBuilder(64);
                GetClassName(child, className, className.Capacity);
                string value = className.ToString();
                if (string.Equals(value, "Button", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "ComboBox", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "ComboLBox", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "ScrollBar", StringComparison.OrdinalIgnoreCase))
                {
                    AllowDarkModeForWindow(child, true);
                    // O tema Explorer escuro dos Buttons/ComboBox depende do
                    // SetPreferredAppMode(ForceDark) chamado no boot.
                    SetWindowTheme(
                        child,
                        string.Equals(value, "ComboBox", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(value, "ComboLBox", StringComparison.OrdinalIgnoreCase)
                            ? "DarkMode_CFD"
                            : "DarkMode_Explorer",
                        string.Equals(value, "ScrollBar", StringComparison.OrdinalIgnoreCase)
                            ? "ScrollBar"
                            : null);
                    InvalidateRect(child, IntPtr.Zero, true);
                }
                if (string.Equals(value, "Button", StringComparison.OrdinalIgnoreCase))
                {
                    int buttonType = GetWindowLong(child, GwlStyle) & ButtonTypeMask;
                    if (buttonType == 0 || buttonType == DefaultPushButton)
                    {
                        TryAttachButton(child);
                    }
                }
                else if (string.Equals(value, "Static", StringComparison.OrdinalIgnoreCase))
                {
                    int staticType = GetWindowLong(child, GwlStyle) & 0x001F;
                    if (staticType >= 0x0010 && staticType <= 0x0012)
                    {
                        StringBuilder caption = new StringBuilder(8);
                        if (GetWindowText(child, caption, caption.Capacity) == 0)
                        {
                            // Separadores SS_ETCHED* são desenhados com cores do
                            // sistema e viram linhas brancas no fundo escuro.
                            ShowWindow(child, 0);
                        }
                    }
                }
            }
            catch
            {
            }

            return true;
        }

        private static void TryAttachButton(IntPtr hwnd)
        {
            try
            {
                lock (StateGate)
                {
                    if (ButtonAttached.ContainsKey(hwnd))
                    {
                        return;
                    }
                }

                if (!NativeWindowApi.SetWindowSubclass(
                    hwnd,
                    SharedButtonSubclassProc,
                    ButtonSubclassId,
                    UIntPtr.Zero))
                {
                    return;
                }

                lock (StateGate)
                {
                    ButtonAttached[hwnd] = 0;
                }
            }
            catch
            {
            }
        }

        private static IntPtr ButtonSubclassCallback(
            IntPtr hwnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam,
            UIntPtr idSubclass,
            UIntPtr refData)
        {
            try
            {
                switch (message)
                {
                    case WmEraseBkgnd:
                        return new IntPtr(1);

                    case WmPaint:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        IntPtr hdc = GetDC(hwnd);
                        try
                        {
                            PaintNativeButton(hwnd, hdc);
                        }
                        finally
                        {
                            if (hdc != IntPtr.Zero)
                            {
                                ReleaseDC(hwnd, hdc);
                            }
                        }
                        return result;
                    }

                    case WmPrint:
                    case WmPrintClient:
                    {
                        IntPtr result = NativeWindowApi.DefSubclassProc(
                            hwnd,
                            message,
                            wParam,
                            lParam);
                        PaintNativeButton(hwnd, wParam);
                        return result;
                    }

                    case WmNcDestroy:
                        lock (StateGate)
                        {
                            ButtonAttached.Remove(hwnd);
                        }
                        NativeWindowApi.RemoveWindowSubclass(
                            hwnd,
                            SharedButtonSubclassProc,
                            ButtonSubclassId);
                        break;
                }
            }
            catch
            {
            }

            return NativeWindowApi.DefSubclassProc(hwnd, message, wParam, lParam);
        }

        private static void PaintNativeButton(IntPtr hwnd, IntPtr hdc)
        {
            try
            {
                if (hdc == IntPtr.Zero)
                {
                    return;
                }

                NativeRect client;
                if (!GetClientRect(hwnd, out client))
                {
                    return;
                }

                int width = client.Right - client.Left;
                int height = client.Bottom - client.Top;
                if (width <= 0 || height <= 0)
                {
                    return;
                }

                StringBuilder captionBuilder = new StringBuilder(256);
                GetWindowText(hwnd, captionBuilder, captionBuilder.Capacity);
                string caption = captionBuilder.ToString();
                bool enabled = IsWindowEnabled(hwnd);
                int style = GetWindowLong(hwnd, GwlStyle);
                bool isDefault = (style & ButtonTypeMask) == DefaultPushButton;

                IntPtr fontHandle = SendMessage(hwnd, WmGetFont, IntPtr.Zero, IntPtr.Zero);
                Font font = null;
                bool ownsFont = false;
                try
                {
                    if (fontHandle != IntPtr.Zero)
                    {
                        font = Font.FromHfont(fontHandle);
                        ownsFont = true;
                    }
                    else
                    {
                        font = Control.DefaultFont;
                    }

                    using (Graphics graphics = Graphics.FromHdc(hdc))
                    {
                        using (SolidBrush background = new SolidBrush(ThemePalette.Surface))
                        {
                            graphics.FillRectangle(background, 0, 0, width, height);
                        }

                        using (Pen border = new Pen(
                            isDefault ? ThemePalette.Accent : ThemePalette.Border))
                        {
                            graphics.DrawRectangle(border, 0, 0, width - 1, height - 1);
                        }

                        Rectangle textBounds = new Rectangle(
                            2,
                            1,
                            Math.Max(0, width - 4),
                            Math.Max(0, height - 2));
                        TextRenderer.DrawText(
                            graphics,
                            caption,
                            font,
                            textBounds,
                            enabled ? ThemePalette.Text : ThemePalette.TextDisabled,
                            TextFormatFlags.HorizontalCenter
                                | TextFormatFlags.VerticalCenter
                                | TextFormatFlags.SingleLine
                                | TextFormatFlags.EndEllipsis);
                    }
                }
                finally
                {
                    if (ownsFont && font != null)
                    {
                        font.Dispose();
                    }
                }
            }
            catch
            {
            }
        }

        private static void PaintDialogBackground(
            IntPtr hwnd,
            IntPtr hdc,
            int offsetX,
            int offsetY)
        {
            try
            {
                IntPtr brush = GetBackgroundBrush();
                NativeRect client;
                if (brush == IntPtr.Zero || !GetClientRect(hwnd, out client))
                {
                    return;
                }

                int width = client.Right - client.Left;
                int height = client.Bottom - client.Top;
                if (width <= 0 || height <= 0)
                {
                    return;
                }

                IntPtr region = CreateRectRgn(
                    offsetX,
                    offsetY,
                    offsetX + width,
                    offsetY + height);
                if (region == IntPtr.Zero)
                {
                    return;
                }

                try
                {
                    EnumChildWindows(
                        hwnd,
                        delegate(IntPtr child, IntPtr lParam)
                        {
                            try
                            {
                                if (IsWindowVisible(child))
                                {
                                    NativeRect childRect;
                                    if (GetWindowRect(child, out childRect))
                                    {
                                        MapWindowPoints(IntPtr.Zero, hwnd, ref childRect, 2);
                                        childRect.Left += offsetX;
                                        childRect.Right += offsetX;
                                        childRect.Top += offsetY;
                                        childRect.Bottom += offsetY;
                                        IntPtr childRegion = CreateRectRgn(
                                            childRect.Left,
                                            childRect.Top,
                                            childRect.Right,
                                            childRect.Bottom);
                                        if (childRegion != IntPtr.Zero)
                                        {
                                            CombineRgn(region, region, childRegion, RgnDiff);
                                            DeleteObject(childRegion);
                                        }
                                    }
                                }
                            }
                            catch
                            {
                            }
                            return true;
                        },
                        IntPtr.Zero);

                    IntPtr targetDc = hdc;
                    bool releaseDc = false;
                    if (targetDc == IntPtr.Zero)
                    {
                        targetDc = GetDC(hwnd);
                        releaseDc = targetDc != IntPtr.Zero;
                    }

                    if (targetDc != IntPtr.Zero)
                    {
                        try
                        {
                            FillRgn(targetDc, region, brush);
                        }
                        finally
                        {
                            if (releaseDc)
                            {
                                ReleaseDC(hwnd, targetDc);
                            }
                        }
                    }
                }
                finally
                {
                    DeleteObject(region);
                }
            }
            catch
            {
            }
        }

        private static void GetClientOffset(IntPtr hwnd, out int offsetX, out int offsetY)
        {
            offsetX = 0;
            offsetY = 0;
            try
            {
                NativeRect window;
                NativeRect client;
                if (!GetWindowRect(hwnd, out window) || !GetClientRect(hwnd, out client))
                {
                    return;
                }

                // O DC de WM_PRINT usa a origem da janela (inclui a área não
                // cliente); WM_PAINT/WM_PRINTCLIENT usam a origem do cliente.
                int windowWidth = window.Right - window.Left;
                int windowHeight = window.Bottom - window.Top;
                int clientWidth = client.Right - client.Left;
                int clientHeight = client.Bottom - client.Top;
                offsetX = Math.Max(0, (windowWidth - clientWidth) / 2);
                offsetY = Math.Max(0, windowHeight - clientHeight);
            }
            catch
            {
                offsetX = 0;
                offsetY = 0;
            }
        }

        private static IntPtr GetBackgroundBrush()
        {
            IntPtr brush = _backgroundBrush;
            if (brush != IntPtr.Zero)
            {
                return brush;
            }

            try
            {
                IntPtr created = CreateSolidBrush(ToColorRef(ThemePalette.Background));
                IntPtr existing = Interlocked.CompareExchange(ref _backgroundBrush, created, IntPtr.Zero);
                if (existing != IntPtr.Zero)
                {
                    if (created != IntPtr.Zero)
                    {
                        DeleteObject(created);
                    }
                    return existing;
                }
                return created;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        private static uint ToColorRef(Color color)
        {
            return unchecked((uint)ColorTranslator.ToWin32(color));
        }
    }
}
