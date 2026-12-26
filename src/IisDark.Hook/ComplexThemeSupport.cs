using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal static class ComplexThemeSupport
    {
        private static readonly MethodInfo TextFormatFlagsMethod =
            typeof(ControlPaint).GetMethod(
                "CreateTextFormatFlags",
                BindingFlags.Static | BindingFlags.NonPublic);
        private const uint LvmGetGroupRect = 0x1062;
        private const int LvggrHeader = 1;
        private static readonly FieldInfo ListViewGroupIdField =
            typeof(ListViewGroup).GetField(
                "id",
                BindingFlags.Instance | BindingFlags.NonPublic);
        private const string AlertsPanelTypeName =
            "Microsoft.Web.Management.Host.UserInterface.Tasks.AlertsPanel";
        private static FieldInfo _taskLinesField;
        private static FieldInfo _taskLineHeightsField;

        [StructLayout(LayoutKind.Sequential)]
        private struct ListViewRect
        {
            internal int left;
            internal int top;
            internal int right;
            internal int bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(
            IntPtr windowHandle,
            uint message,
            IntPtr wParam,
            ref ListViewRect rectangle);

        [ThreadStatic]
        private static bool _drawingGroupHeaders;

        internal static bool Apply(Control control, Color foreground)
        {
            bool changed = false;
            changed |= NativeScrollBarTheme.Apply(control);
            DataGridView dataGridView = control as DataGridView;
            if (dataGridView != null)
            {
                changed |= ApplyDataGridView(dataGridView, foreground);
            }

            PropertyGrid propertyGrid = control as PropertyGrid;
            if (propertyGrid != null)
            {
                changed |= ApplyPropertyGrid(propertyGrid);
            }

            TabControl tabControl = control as TabControl;
            if (tabControl != null)
            {
                changed |= IisDarkTabControlTheme.Apply(tabControl);
            }

            ComboBox comboBox = control as ComboBox;
            if (comboBox != null)
            {
                changed |= IisDarkComboBoxTheme.Apply(comboBox);
            }

            TreeView treeView = control as TreeView;
            if (treeView != null)
            {
                changed |= IisDarkTreeViewTheme.Apply(treeView);
            }

            return changed;
        }

        internal static void DiscoverComponents(Control root)
        {
            IisDarkToolTipTheme.Discover(root);
        }

        internal static void AttachPaintHandlers(Control control)
        {
            try
            {
                if (control.GetType() == typeof(Label))
                {
                    control.Paint += OnDisabledLabelPaint;
                }
                else if (control is GroupBox)
                {
                    control.Paint += OnGroupBoxCaptionPaint;
                }
                else if (control is ButtonBase)
                {
                    control.Paint += OnDisabledButtonPaint;
                    if (control is CheckBox || control is RadioButton)
                    {
                        control.Paint += OnCheckGlyphPaint;
                    }
                }
            }
            catch
            {
                // O desenho padrão continua valendo se o evento não puder ser ligado.
            }
        }

        internal static void AfterNativePaint(IntPtr hwnd, IntPtr hdc)
        {
            if (_drawingGroupHeaders)
            {
                return;
            }

            _drawingGroupHeaders = true;
            try
            {
                Control control = Control.FromHandle(hwnd);
                if (control == null
                    || control.IsDisposed
                    || control.Disposing
                    || !control.IsHandleCreated)
                {
                    return;
                }

                TextBox textBox = control as TextBox;
                ListView listView = control as ListView;
                bool alertsPanel = string.Equals(
                    control.GetType().FullName,
                    AlertsPanelTypeName,
                    StringComparison.Ordinal);
                if (textBox == null
                    && !alertsPanel
                    && (listView == null
                        || !listView.ShowGroups
                        || listView.Groups.Count == 0
                        || ListViewGroupIdField == null))
                {
                    return;
                }

                using (Graphics graphics = hdc != IntPtr.Zero
                    ? Graphics.FromHdc(hdc)
                    : Graphics.FromHwnd(hwnd))
                {
                    if (textBox != null)
                    {
                        DrawDisabledTextBox(textBox, graphics);
                    }
                    else if (alertsPanel)
                    {
                        DrawTaskPanelAlerts(control, graphics);
                    }
                    else
                    {
                        DrawGroupHeaders(listView, graphics);
                    }
                }
            }
            catch
            {
                // O desenho nativo do ListView permanece válido se o overlay falhar.
            }
            finally
            {
                _drawingGroupHeaders = false;
            }
        }

        private static void DrawGroupHeaders(ListView listView, Graphics graphics)
        {
            Rectangle client = listView.ClientRectangle;
            Color background = listView.BackColor;
            using (Font headerFont = new Font(
                listView.Font,
                listView.Font.Style | FontStyle.Bold))
            {
                foreach (ListViewGroup group in listView.Groups)
                {
                    if (group.Items.Count == 0)
                    {
                        continue;
                    }

                    object idValue = ListViewGroupIdField.GetValue(group);
                    if (!(idValue is int))
                    {
                        continue;
                    }

                    ListViewRect rectangle = new ListViewRect();
                    rectangle.top = LvggrHeader;
                    IntPtr result = SendMessage(
                        listView.Handle,
                        LvmGetGroupRect,
                        new IntPtr((int)idValue),
                        ref rectangle);
                    if (result == IntPtr.Zero)
                    {
                        continue;
                    }

                    Rectangle header = Rectangle.FromLTRB(
                        rectangle.left,
                        rectangle.top,
                        rectangle.right,
                        rectangle.bottom);
                    if (header.Width <= 0
                        || header.Height <= 0
                        || !client.IntersectsWith(header))
                    {
                        continue;
                    }

                    string text = group.Header;
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }

                    int textWidth = TextRenderer.MeasureText(
                        graphics,
                        text,
                        headerFont,
                        Size.Empty,
                        TextFormatFlags.SingleLine
                            | TextFormatFlags.NoPrefix
                            | TextFormatFlags.NoPadding).Width;
                    int availableWidth = header.Width - 4 - 28;
                    if (availableWidth <= 0)
                    {
                        continue;
                    }

                    Rectangle textBounds = new Rectangle(
                        header.Left + 4,
                        header.Top + 1,
                        Math.Min(textWidth + 10, availableWidth),
                        Math.Max(0, header.Height - 2));
                    TextRenderer.DrawText(
                        graphics,
                        text,
                        headerFont,
                        textBounds,
                        ThemePalette.Accent,
                        background,
                        TextFormatFlags.SingleLine
                            | TextFormatFlags.NoPrefix
                            | TextFormatFlags.VerticalCenter
                            | TextFormatFlags.Left
                            | TextFormatFlags.EndEllipsis);

                    int separatorStart = textBounds.Right + 6;
                    int separatorEnd = header.Right - 28;
                    if (separatorEnd - separatorStart > 4)
                    {
                        int separatorY = header.Top + (header.Height / 2);
                        using (Pen separatorPen = new Pen(ThemePalette.Border))
                        {
                            graphics.DrawLine(
                                separatorPen,
                                separatorStart,
                                separatorY,
                                separatorEnd,
                                separatorY);
                        }
                    }
                }
            }
        }

        private static void DrawTaskPanelAlerts(Control control, Graphics graphics)
        {
            try
            {
                if (_taskLinesField == null || _taskLineHeightsField == null)
                {
                    _taskLinesField = FindField(control.GetType(), "_lines");
                    _taskLineHeightsField = FindField(control.GetType(), "_lineHeights");
                }

                if (_taskLinesField == null || _taskLineHeightsField == null)
                {
                    return;
                }

                System.Collections.IList lines =
                    _taskLinesField.GetValue(control) as System.Collections.IList;
                System.Collections.IList heights =
                    _taskLineHeightsField.GetValue(control) as System.Collections.IList;
                if (lines == null || heights == null)
                {
                    return;
                }

                ScrollableControl scrollable = control as ScrollableControl;
                bool verticalScroll = scrollable != null && scrollable.VerticalScroll.Visible;
                int top = 4 + (verticalScroll ? scrollable.AutoScrollPosition.Y : 0);
                int lineWidth = control.Width
                    - 2
                    - (verticalScroll ? SystemInformation.VerticalScrollBarWidth : 0);
                int count = Math.Min(lines.Count, heights.Count);
                for (int i = 0; i < count; i++)
                {
                    object line = lines[i];
                    int height = (int)heights[i];
                    if (height <= 0)
                    {
                        continue;
                    }

                    if (line != null
                        && string.Equals(
                            line.GetType().Name,
                            "MessageTaskItemLine",
                            StringComparison.Ordinal))
                    {
                        Rectangle bounds = new Rectangle(
                            4,
                            top,
                            Math.Max(0, lineWidth - 8),
                            Math.Max(0, height - 5));
                        if (bounds.Width > 0 && bounds.Height > 0)
                        {
                            using (SolidBrush fill = new SolidBrush(ThemePalette.AlertBackground))
                            {
                                graphics.FillRectangle(fill, bounds);
                            }

                            using (Pen border = new Pen(ThemePalette.AlertBorder))
                            {
                                graphics.DrawRectangle(
                                    border,
                                    bounds.Left,
                                    bounds.Top,
                                    bounds.Width - 1,
                                    bounds.Height - 1);
                            }
                        }
                    }

                    top += height;
                }
            }
            catch
            {
                // O gradiente nativo do TaskPanel continua válido se o overlay falhar.
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(
                    name,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }
            }

            return null;
        }

        private static void DrawDisabledTextBox(TextBox textBox, Graphics graphics)
        {
            if (textBox.Enabled
                || string.IsNullOrEmpty(textBox.Text)
                || textBox.Multiline
                || textBox.ScrollBars != ScrollBars.None
                || textBox.UseSystemPasswordChar
                || textBox.PasswordChar != '\0')
            {
                return;
            }

            Rectangle bounds = textBox.ClientRectangle;
            using (SolidBrush background = new SolidBrush(textBox.BackColor))
            {
                graphics.FillRectangle(background, bounds);
            }

            bounds.X += 2;
            bounds.Width = Math.Max(0, bounds.Width - 4);
            TextFormatFlags flags = TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis;
            if (textBox.TextAlign == HorizontalAlignment.Center)
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            else if (textBox.TextAlign == HorizontalAlignment.Right)
            {
                flags |= TextFormatFlags.Right;
            }
            else
            {
                flags |= TextFormatFlags.Left;
            }
            if (textBox.RightToLeft == RightToLeft.Yes)
            {
                flags |= TextFormatFlags.RightToLeft;
            }
            TextRenderer.DrawText(
                graphics,
                textBox.Text,
                textBox.Font,
                bounds,
                ThemePalette.TextDisabled,
                textBox.BackColor,
                flags);
        }

        private static void OnDisabledLabelPaint(object sender, PaintEventArgs e)
        {
            Label label = sender as Label;
            if (label == null || label.Enabled || label.Image != null || label.Text.Length == 0)
            {
                return;
            }

            try
            {
                using (SolidBrush background = new SolidBrush(label.BackColor))
                {
                    e.Graphics.FillRectangle(background, label.ClientRectangle);
                }

                Rectangle textBounds = Inset(label.ClientRectangle, label.Padding);
                TextRenderer.DrawText(
                    e.Graphics,
                    label.Text,
                    label.Font,
                    textBounds,
                    ThemePalette.TextDisabled,
                    GetTextFormatFlags(
                        label,
                        label.TextAlign,
                        label.AutoEllipsis,
                        label.UseMnemonic));
            }
            catch
            {
                // Mantém o último desenho válido; pintura não pode propagar exceção.
            }
        }

        private static void OnGroupBoxCaptionPaint(object sender, PaintEventArgs e)
        {
            GroupBox groupBox = sender as GroupBox;
            if (groupBox == null
                || string.IsNullOrEmpty(groupBox.Text))
            {
                return;
            }

            try
            {
                TextFormatFlags flags = TextFormatFlags.TextBoxControl
                    | TextFormatFlags.WordBreak
                    | TextFormatFlags.PreserveGraphicsClipping
                    | TextFormatFlags.PreserveGraphicsTranslateTransform
                    | TextFormatFlags.HidePrefix;
                if (groupBox.RightToLeft == RightToLeft.Yes)
                {
                    flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
                }

                Rectangle bounds = groupBox.ClientRectangle;
                bool visualStyles = Application.RenderWithVisualStyles;
                Rectangle textBounds = bounds;
                textBounds.Width = Math.Max(0, bounds.Width - (visualStyles ? 14 : 16));
                Size measured = TextRenderer.MeasureText(
                    e.Graphics,
                    groupBox.Text,
                    groupBox.Font,
                    new Size(textBounds.Width, textBounds.Height),
                    flags);
                textBounds.Width = measured.Width;
                textBounds.Height = measured.Height;
                if ((flags & TextFormatFlags.Right) == TextFormatFlags.Right)
                {
                    textBounds.X = bounds.Right - textBounds.Width - (visualStyles ? 6 : 8);
                }
                else
                {
                    textBounds.X += visualStyles ? 6 : 8;
                }

                Color textColor = groupBox.Enabled
                    ? ThemePalette.Text
                    : ThemePalette.TextDisabled;
                TextRenderer.DrawText(
                    e.Graphics,
                    groupBox.Text,
                    groupBox.Font,
                    textBounds,
                    textColor,
                    groupBox.BackColor,
                    flags);
            }
            catch
            {
                // O caption já desenhado pelo GroupBox permanece válido se o overlay falhar.
            }
        }

        private static void OnCheckGlyphPaint(object sender, PaintEventArgs e)
        {
            CheckBox checkBox = sender as CheckBox;
            RadioButton radioButton = sender as RadioButton;
            if (checkBox == null && radioButton == null)
            {
                return;
            }

            bool marked = checkBox != null
                ? checkBox.CheckState != CheckState.Unchecked
                : radioButton.Checked;
            if (!marked)
            {
                return;
            }

            try
            {
                ButtonBase button = (ButtonBase)sender;
                Rectangle textBounds;
                Rectangle checkBounds;
                if (!TryGetNativeButtonLayout(
                    button,
                    e,
                    out textBounds,
                    out checkBounds)
                    || checkBounds.Width < 3
                    || checkBounds.Height < 3)
                {
                    return;
                }

                Graphics graphics = e.Graphics;
                SmoothingMode savedSmoothing = graphics.SmoothingMode;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                try
                {
                    using (SolidBrush accent = new SolidBrush(ThemePalette.Accent))
                    {
                        if (radioButton != null)
                        {
                            graphics.FillEllipse(accent, checkBounds);
                            float dotWidth = checkBounds.Width * 0.38f;
                            float dotHeight = checkBounds.Height * 0.38f;
                            RectangleF dot = new RectangleF(
                                checkBounds.Left + ((checkBounds.Width - dotWidth) / 2f),
                                checkBounds.Top + ((checkBounds.Height - dotHeight) / 2f),
                                dotWidth,
                                dotHeight);
                            using (SolidBrush dotBrush = new SolidBrush(Color.White))
                            {
                                graphics.FillEllipse(dotBrush, dot);
                            }
                        }
                        else
                        {
                            graphics.FillRectangle(accent, checkBounds);
                            if (checkBox.CheckState == CheckState.Indeterminate)
                            {
                                float thickness = Math.Max(1.5f, checkBounds.Height * 0.14f);
                                using (Pen dash = new Pen(Color.White, thickness))
                                {
                                    dash.StartCap = LineCap.Round;
                                    dash.EndCap = LineCap.Round;
                                    float dashY = checkBounds.Top + (checkBounds.Height * 0.5f);
                                    graphics.DrawLine(
                                        dash,
                                        checkBounds.Left + (checkBounds.Width * 0.24f),
                                        dashY,
                                        checkBounds.Left + (checkBounds.Width * 0.76f),
                                        dashY);
                                }
                            }
                            else
                            {
                                float thickness = Math.Max(1.5f, checkBounds.Height * 0.15f);
                                using (Pen tick = new Pen(Color.White, thickness))
                                {
                                    tick.StartCap = LineCap.Round;
                                    tick.EndCap = LineCap.Round;
                                    tick.LineJoin = LineJoin.Round;
                                    graphics.DrawLines(
                                        tick,
                                        new PointF[]
                                        {
                                            new PointF(
                                                checkBounds.Left + (checkBounds.Width * 0.20f),
                                                checkBounds.Top + (checkBounds.Height * 0.52f)),
                                            new PointF(
                                                checkBounds.Left + (checkBounds.Width * 0.42f),
                                                checkBounds.Top + (checkBounds.Height * 0.75f)),
                                            new PointF(
                                                checkBounds.Left + (checkBounds.Width * 0.80f),
                                                checkBounds.Top + (checkBounds.Height * 0.27f))
                                        });
                                }
                            }
                        }
                    }
                }
                finally
                {
                    graphics.SmoothingMode = savedSmoothing;
                }
            }
            catch
            {
                // O glifo nativo continua válido se o desenho próprio falhar.
            }
        }

        private static void OnDisabledButtonPaint(object sender, PaintEventArgs e)
        {
            ButtonBase button = sender as ButtonBase;
            if (button == null
                || button.Enabled
                || button.Image != null
                || string.IsNullOrEmpty(button.Text))
            {
                return;
            }

            try
            {
                Rectangle textBounds = Inset(button.ClientRectangle, button.Padding);
                CheckBox checkBox = button as CheckBox;
                RadioButton radioButton = button as RadioButton;
                bool canClearTextArea = checkBox == null && radioButton == null;
                Rectangle nativeBounds;
                bool usedNativeBounds = TryGetNativeButtonTextBounds(button, e, out nativeBounds);
                if (usedNativeBounds)
                {
                    textBounds = nativeBounds;
                    canClearTextArea = true;
                }
                ContentAlignment checkAlign = checkBox != null
                    ? checkBox.CheckAlign
                    : (radioButton != null ? radioButton.CheckAlign : ContentAlignment.MiddleLeft);
                if (!usedNativeBounds && (checkBox != null || radioButton != null))
                {
                    ContentAlignment left = ContentAlignment.TopLeft
                        | ContentAlignment.MiddleLeft
                        | ContentAlignment.BottomLeft;
                    ContentAlignment right = ContentAlignment.TopRight
                        | ContentAlignment.MiddleRight
                        | ContentAlignment.BottomRight;
                    int glyphWidth = Math.Min(20, Math.Max(12, button.Height));
                    if ((checkAlign & left) != 0)
                    {
                        textBounds.X += glyphWidth;
                        textBounds.Width = Math.Max(0, textBounds.Width - glyphWidth);
                        canClearTextArea = true;
                    }
                    else if ((checkAlign & right) != 0)
                    {
                        textBounds.Width = Math.Max(0, textBounds.Width - glyphWidth);
                        canClearTextArea = true;
                    }
                }

                if (canClearTextArea)
                {
                    Rectangle clearBounds = textBounds;
                    if (!usedNativeBounds && checkBox == null && radioButton == null)
                    {
                        // Em Button a área de texto é quase todo o cliente; recuar evita
                        // apagar a borda desenhada pelo FlatStyle.
                        clearBounds.Inflate(-2, -2);
                        if (clearBounds.Width <= 0 || clearBounds.Height <= 0)
                        {
                            clearBounds = textBounds;
                        }
                    }

                    using (SolidBrush background = new SolidBrush(button.BackColor))
                    {
                        e.Graphics.FillRectangle(background, clearBounds);
                    }
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    button.Text,
                    button.Font,
                    textBounds,
                    ThemePalette.TextDisabled,
                    GetTextFormatFlags(
                        button,
                        button.TextAlign,
                        button.AutoEllipsis,
                        button.UseMnemonic));
            }
            catch
            {
                // Mantém o último desenho válido; pintura não pode propagar exceção.
            }
        }

        private static bool TryGetNativeButtonLayout(
            ButtonBase button,
            PaintEventArgs paintEvent,
            out Rectangle textBounds,
            out Rectangle checkBounds)
        {
            textBounds = Rectangle.Empty;
            checkBounds = Rectangle.Empty;
            try
            {
                PropertyInfo adapterProperty = typeof(ButtonBase).GetProperty(
                    "Adapter",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (adapterProperty == null)
                {
                    return false;
                }

                object adapter = adapterProperty.GetValue(button, null);
                if (adapter == null)
                {
                    return false;
                }

                MethodInfo adapterLayoutMethod = adapter.GetType().GetMethod(
                    "Layout",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new Type[] { typeof(PaintEventArgs) },
                    null);
                if (adapterLayoutMethod == null)
                {
                    return false;
                }

                object layoutOptions = adapterLayoutMethod.Invoke(
                    adapter,
                    new object[] { paintEvent });
                if (layoutOptions == null)
                {
                    return false;
                }

                object layout = null;
                for (Type type = layoutOptions.GetType();
                    type != null && layout == null;
                    type = type.BaseType)
                {
                    MethodInfo layoutMethod = type.GetMethod(
                        "Layout",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        Type.EmptyTypes,
                        null);
                    if (layoutMethod != null)
                    {
                        layout = layoutMethod.Invoke(layoutOptions, null);
                    }
                }
                if (layout == null)
                {
                    return false;
                }

                FieldInfo textBoundsField = layout.GetType().GetField(
                    "textBounds",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (textBoundsField == null)
                {
                    return false;
                }

                Rectangle bounds = (Rectangle)textBoundsField.GetValue(layout);
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    return false;
                }

                textBounds = bounds;
                FieldInfo checkBoundsField = layout.GetType().GetField(
                    "checkBounds",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (checkBoundsField != null)
                {
                    checkBounds = (Rectangle)checkBoundsField.GetValue(layout);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetNativeButtonTextBounds(
            ButtonBase button,
            PaintEventArgs paintEvent,
            out Rectangle textBounds)
        {
            Rectangle checkBounds;
            return TryGetNativeButtonLayout(button, paintEvent, out textBounds, out checkBounds);
        }

        private static Rectangle Inset(Rectangle bounds, Padding padding)
        {
            return new Rectangle(
                bounds.Left + padding.Left,
                bounds.Top + padding.Top,
                Math.Max(0, bounds.Width - padding.Horizontal),
                Math.Max(0, bounds.Height - padding.Vertical));
        }

        private static TextFormatFlags GetTextFormatFlags(
            Control control,
            ContentAlignment textAlign,
            bool autoEllipsis,
            bool useMnemonic)
        {
            if (TextFormatFlagsMethod != null)
            {
                try
                {
                    return (TextFormatFlags)TextFormatFlagsMethod.Invoke(
                        null,
                        new object[] { control, textAlign, autoEllipsis, useMnemonic });
                }
                catch
                {
                }
            }

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;
            if ((textAlign & (ContentAlignment.MiddleCenter
                | ContentAlignment.TopCenter
                | ContentAlignment.BottomCenter)) != 0)
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            else if ((textAlign & (ContentAlignment.MiddleRight
                | ContentAlignment.TopRight
                | ContentAlignment.BottomRight)) != 0)
            {
                flags |= TextFormatFlags.Right;
            }
            if (autoEllipsis)
            {
                flags |= TextFormatFlags.EndEllipsis;
            }
            if (!useMnemonic)
            {
                flags |= TextFormatFlags.NoPrefix;
            }
            return flags;
        }

        private static bool ApplyDataGridView(DataGridView grid, Color foreground)
        {
            bool changed = false;
            if (grid.EnableHeadersVisualStyles)
            {
                grid.EnableHeadersVisualStyles = false;
                changed = true;
            }

            if (grid.BackgroundColor != ThemePalette.Background)
            {
                grid.BackgroundColor = ThemePalette.Background;
                changed = true;
            }

            if (grid.GridColor != ThemePalette.Border)
            {
                grid.GridColor = ThemePalette.Border;
                changed = true;
            }

            changed |= SetCellStyle(
                grid.DefaultCellStyle,
                ThemePalette.Surface,
                foreground,
                ThemePalette.Selection,
                ThemePalette.Text);
            changed |= SetCellStyle(
                grid.RowsDefaultCellStyle,
                ThemePalette.Surface,
                foreground,
                ThemePalette.Selection,
                ThemePalette.Text);
            changed |= SetCellStyle(
                grid.AlternatingRowsDefaultCellStyle,
                ThemePalette.SurfaceAlt,
                foreground,
                ThemePalette.Selection,
                ThemePalette.Text);
            changed |= SetCellStyle(
                grid.ColumnHeadersDefaultCellStyle,
                ThemePalette.SurfaceRaised,
                ThemePalette.Text,
                ThemePalette.SurfaceRaised,
                ThemePalette.Text);
            changed |= SetCellStyle(
                grid.RowHeadersDefaultCellStyle,
                ThemePalette.Background,
                foreground,
                ThemePalette.Selection,
                ThemePalette.Text);
            return changed;
        }

        private static bool SetCellStyle(
            DataGridViewCellStyle style,
            Color background,
            Color foreground,
            Color selectionBackground,
            Color selectionForeground)
        {
            bool changed = false;
            if (style.BackColor != background)
            {
                style.BackColor = background;
                changed = true;
            }

            if (style.ForeColor != foreground)
            {
                style.ForeColor = foreground;
                changed = true;
            }

            if (style.SelectionBackColor != selectionBackground)
            {
                style.SelectionBackColor = selectionBackground;
                changed = true;
            }

            if (style.SelectionForeColor != selectionForeground)
            {
                style.SelectionForeColor = selectionForeground;
                changed = true;
            }

            return changed;
        }

        private static bool ApplyPropertyGrid(PropertyGrid grid)
        {
            bool changed = false;

            if (grid.ViewBackColor != ThemePalette.Surface)
            {
                grid.ViewBackColor = ThemePalette.Surface;
                changed = true;
            }

            if (grid.ViewForeColor != ThemePalette.Text)
            {
                grid.ViewForeColor = ThemePalette.Text;
                changed = true;
            }

            if (grid.ViewBorderColor != ThemePalette.Border)
            {
                grid.ViewBorderColor = ThemePalette.Border;
                changed = true;
            }

            if (grid.CategoryForeColor != ThemePalette.Text)
            {
                grid.CategoryForeColor = ThemePalette.Text;
                changed = true;
            }

            if (grid.CategorySplitterColor != ThemePalette.Border)
            {
                grid.CategorySplitterColor = ThemePalette.Border;
                changed = true;
            }

            if (grid.CommandsBackColor != ThemePalette.Surface)
            {
                grid.CommandsBackColor = ThemePalette.Surface;
                changed = true;
            }

            if (grid.CommandsForeColor != ThemePalette.Text)
            {
                grid.CommandsForeColor = ThemePalette.Text;
                changed = true;
            }

            if (grid.CommandsBorderColor != ThemePalette.Border)
            {
                grid.CommandsBorderColor = ThemePalette.Border;
                changed = true;
            }

            if (grid.CommandsLinkColor != ThemePalette.Accent)
            {
                grid.CommandsLinkColor = ThemePalette.Accent;
                changed = true;
            }

            if (grid.CommandsActiveLinkColor != ThemePalette.AccentHover)
            {
                grid.CommandsActiveLinkColor = ThemePalette.AccentHover;
                changed = true;
            }

            if (grid.CommandsDisabledLinkColor != ThemePalette.TextDisabled)
            {
                grid.CommandsDisabledLinkColor = ThemePalette.TextDisabled;
                changed = true;
            }

            if (grid.HelpBackColor != ThemePalette.Background)
            {
                grid.HelpBackColor = ThemePalette.Background;
                changed = true;
            }

            if (grid.HelpForeColor != ThemePalette.Text)
            {
                grid.HelpForeColor = ThemePalette.Text;
                changed = true;
            }

            if (grid.HelpBorderColor != ThemePalette.Border)
            {
                grid.HelpBorderColor = ThemePalette.Border;
                changed = true;
            }

            if (grid.LineColor != ThemePalette.Border)
            {
                grid.LineColor = ThemePalette.Border;
                changed = true;
            }

            if (grid.DisabledItemForeColor != ThemePalette.TextDisabled)
            {
                grid.DisabledItemForeColor = ThemePalette.TextDisabled;
                changed = true;
            }

            if (grid.SelectedItemWithFocusBackColor != ThemePalette.Selection)
            {
                grid.SelectedItemWithFocusBackColor = ThemePalette.Selection;
                changed = true;
            }

            if (grid.SelectedItemWithFocusForeColor != ThemePalette.Text)
            {
                grid.SelectedItemWithFocusForeColor = ThemePalette.Text;
                changed = true;
            }

            return changed;
        }
    }

    internal static class IisDarkTreeViewTheme
    {
        private static readonly ConditionalWeakTable<TreeView, object> Attached =
            new ConditionalWeakTable<TreeView, object>();
        private static readonly object Marker = new object();

        internal static bool Apply(TreeView treeView)
        {
            bool changed = false;
            if (treeView.DrawMode != TreeViewDrawMode.OwnerDrawText)
            {
                treeView.DrawMode = TreeViewDrawMode.OwnerDrawText;
                changed = true;
            }

            if (!treeView.HotTracking)
            {
                treeView.HotTracking = true;
                changed = true;
            }
            object marker;
            if (!Attached.TryGetValue(treeView, out marker))
            {
                Attached.Add(treeView, Marker);
                treeView.DrawNode += OnDrawNode;
            }

            return changed;
        }

        private static void OnDrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            try
            {
                TreeView treeView = sender as TreeView;
                if (treeView == null || e.Node == null)
                {
                    return;
                }

                bool selected = (e.State & TreeNodeStates.Selected) != 0;
                bool hot = (e.State & TreeNodeStates.Hot) != 0;
                bool grayed = !treeView.Enabled || (e.State & TreeNodeStates.Grayed) != 0;
                Color background = selected
                    ? ThemePalette.Selection
                    : (hot ? ThemePalette.Hover : ThemePalette.Surface);
                Color foreground = grayed ? ThemePalette.TextDisabled : ThemePalette.Text;
                using (SolidBrush brush = new SolidBrush(background))
                {
                    e.Graphics.FillRectangle(brush, e.Bounds);
                }

                Font font = e.Node.NodeFont ?? treeView.Font;
                TextRenderer.DrawText(
                    e.Graphics,
                    e.Node.Text,
                    font,
                    e.Bounds,
                    foreground,
                    TextFormatFlags.Left
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.SingleLine);
                if ((e.State & TreeNodeStates.Focused) != 0)
                {
                    ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, foreground, background);
                }
            }
            catch
            {
                // Mantém o último desenho válido; eventos de pintura não podem propagar exceção.
            }
        }
    }

    internal static class IisDarkTabControlTheme
    {
        private static readonly ConditionalWeakTable<TabControl, object> Attached =
            new ConditionalWeakTable<TabControl, object>();
        private static readonly object Marker = new object();

        internal static bool Apply(TabControl tabControl)
        {
            bool changed = false;
            if (tabControl.DrawMode != TabDrawMode.OwnerDrawFixed)
            {
                tabControl.DrawMode = TabDrawMode.OwnerDrawFixed;
                changed = true;
            }

            object marker;
            if (!Attached.TryGetValue(tabControl, out marker))
            {
                Attached.Add(tabControl, Marker);
                tabControl.DrawItem += OnDrawItem;
            }

            return changed;
        }

        private static void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            try
            {
                TabControl tabControl = sender as TabControl;
                if (tabControl == null || e.Index < 0 || e.Index >= tabControl.TabPages.Count)
                {
                    return;
                }

                bool selected = e.Index == tabControl.SelectedIndex;
                Color background = selected ? ThemePalette.Surface : ThemePalette.Background;
                Color foreground = tabControl.Enabled
                    ? ThemePalette.Text
                    : ThemePalette.TextDisabled;
                if (e.Index == 0)
                {
                    using (SolidBrush clientBrush = new SolidBrush(ThemePalette.Background))
                    {
                        e.Graphics.FillRectangle(clientBrush, tabControl.ClientRectangle);
                    }
                }

                using (SolidBrush brush = new SolidBrush(background))
                {
                    e.Graphics.FillRectangle(brush, e.Bounds);
                }

                if (selected)
                {
                    using (SolidBrush accent = new SolidBrush(ThemePalette.Accent))
                    {
                        e.Graphics.FillRectangle(
                            accent,
                            e.Bounds.Left,
                            e.Bounds.Top,
                            e.Bounds.Width,
                            2);
                    }
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    tabControl.TabPages[e.Index].Text,
                    e.Font,
                    e.Bounds,
                    foreground,
                    TextFormatFlags.HorizontalCenter
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.SingleLine);
                if ((e.State & DrawItemState.Focus) != 0)
                {
                    e.DrawFocusRectangle();
                }
            }
            catch
            {
                // Mantém o último desenho válido; eventos de pintura não podem propagar exceção.
            }
        }

    }

    internal static class IisDarkComboBoxTheme
    {
        private static readonly ConditionalWeakTable<ComboBox, object> Attached =
            new ConditionalWeakTable<ComboBox, object>();
        private static readonly ConditionalWeakTable<ComboBox, object> Pending =
            new ConditionalWeakTable<ComboBox, object>();
        private static readonly object Marker = new object();

        internal static bool Apply(ComboBox comboBox)
        {
            object marker;
            if (Attached.TryGetValue(comboBox, out marker)
                || Pending.TryGetValue(comboBox, out marker))
            {
                return false;
            }

            try
            {
                Pending.Add(comboBox, Marker);
                comboBox.BeginInvoke((MethodInvoker)delegate
                {
                    Enable(comboBox);
                });
            }
            catch
            {
                try
                {
                    Pending.Remove(comboBox);
                }
                catch
                {
                }
            }

            return false;
        }

        private static void Enable(ComboBox comboBox)
        {
            try
            {
                if (comboBox.IsDisposed || comboBox.Disposing)
                {
                    return;
                }

                object marker;
                if (!Attached.TryGetValue(comboBox, out marker))
                {
                    Attached.Add(comboBox, Marker);
                    comboBox.DrawItem += OnDrawItem;
                }

                if (comboBox.DrawMode != DrawMode.OwnerDrawFixed)
                {
                    comboBox.DrawMode = DrawMode.OwnerDrawFixed;
                }

                comboBox.Invalidate();
            }
            catch
            {
                // O ComboBox continua usando o desenho padrão do sistema.
            }
        }

        private static void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            try
            {
                ComboBox comboBox = sender as ComboBox;
                if (comboBox == null)
                {
                    return;
                }

                bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
                bool selected = !edit && (e.State & DrawItemState.Selected) != 0;
                Color background = edit
                    ? (comboBox.Focused ? ThemePalette.SurfaceFocused : ThemePalette.Surface)
                    : (selected ? ThemePalette.Selection : ThemePalette.Surface);
                Color foreground = comboBox.Enabled
                    ? ThemePalette.Text
                    : ThemePalette.TextDisabled;
                using (SolidBrush brush = new SolidBrush(background))
                {
                    e.Graphics.FillRectangle(brush, e.Bounds);
                }

                string text = comboBox.Text;
                if (e.Index >= 0 && e.Index < comboBox.Items.Count)
                {
                    text = comboBox.GetItemText(comboBox.Items[e.Index]);
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    text ?? string.Empty,
                    e.Font,
                    e.Bounds,
                    foreground,
                    TextFormatFlags.Left
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.SingleLine);
                if (!edit && (e.State & DrawItemState.Focus) != 0)
                {
                    e.DrawFocusRectangle();
                }
            }
            catch
            {
                // Mantém o último desenho válido; eventos de pintura não podem propagar exceção.
            }
        }
    }

    internal static class IisDarkToolTipTheme
    {
        private static readonly ConditionalWeakTable<ToolTip, object> Attached =
            new ConditionalWeakTable<ToolTip, object>();
        private static readonly ConditionalWeakTable<Control, object> Scanned =
            new ConditionalWeakTable<Control, object>();
        private static readonly object Marker = new object();

        internal static void Discover(Control root)
        {
            if (root == null)
            {
                return;
            }

            Queue<Control> queue = new Queue<Control>();
            HashSet<Control> seen = new HashSet<Control>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                Control control = queue.Dequeue();
                if (!seen.Add(control))
                {
                    continue;
                }

                object marker;
                if (!Scanned.TryGetValue(control, out marker))
                {
                    Scanned.Add(control, Marker);
                    DiscoverForControl(control);
                }

                foreach (Control child in control.Controls)
                {
                    queue.Enqueue(child);
                }
            }
        }

        private static void DiscoverForControl(Control control)
        {
            try
            {
                if (control.Site != null && control.Site.Container != null)
                {
                    foreach (IComponent component in control.Site.Container.Components)
                    {
                        ToolTip toolTip = component as ToolTip;
                        if (toolTip != null)
                        {
                            Apply(toolTip);
                        }
                    }
                }

                foreach (FieldInfo field in AllInstanceFields(control.GetType()))
                {
                    object value;
                    try
                    {
                        value = field.GetValue(control);
                    }
                    catch
                    {
                        continue;
                    }

                    if (value == null)
                    {
                        continue;
                    }

                    ToolTip direct = value as ToolTip;
                    if (direct != null)
                    {
                        Apply(direct);
                        continue;
                    }

                    IContainer container = value as IContainer;
                    if (container != null)
                    {
                        foreach (IComponent component in container.Components)
                        {
                            ToolTip toolTip = component as ToolTip;
                            if (toolTip != null)
                            {
                                Apply(toolTip);
                            }
                        }
                    }
                }
            }
            catch
            {
                // Descoberta de ToolTip é opcional e nunca pode quebrar o tema.
            }
        }

        private static void Apply(ToolTip toolTip)
        {
            object marker;
            if (!Attached.TryGetValue(toolTip, out marker))
            {
                Attached.Add(toolTip, Marker);
                toolTip.Draw += OnDraw;
                toolTip.OwnerDraw = true;
            }

            if (toolTip.BackColor != ThemePalette.Surface)
            {
                toolTip.BackColor = ThemePalette.Surface;
            }

            if (toolTip.ForeColor != ThemePalette.Text)
            {
                toolTip.ForeColor = ThemePalette.Text;
            }
        }

        private static void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(ThemePalette.Surface))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            using (Pen border = new Pen(ThemePalette.Border))
            {
                e.Graphics.DrawRectangle(
                    border,
                    e.Bounds.Left,
                    e.Bounds.Top,
                    Math.Max(0, e.Bounds.Width - 1),
                    Math.Max(0, e.Bounds.Height - 1));
            }

            Rectangle textBounds = e.Bounds;
            textBounds.Inflate(-6, -4);
            if (textBounds.Width > 0 && textBounds.Height > 0)
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    e.ToolTipText ?? string.Empty,
                    e.Font,
                    textBounds,
                    ThemePalette.Text,
                    TextFormatFlags.Left
                        | TextFormatFlags.Top
                        | TextFormatFlags.WordBreak
                        | TextFormatFlags.NoPrefix);
            }
        }

        private static IEnumerable<FieldInfo> AllInstanceFields(Type type)
        {
            Type current = type;
            while (current != null && current != typeof(object))
            {
                FieldInfo[] fields = current.GetFields(
                    BindingFlags.Instance
                        | BindingFlags.Public
                        | BindingFlags.NonPublic
                        | BindingFlags.DeclaredOnly);
                foreach (FieldInfo field in fields)
                {
                    yield return field;
                }
                current = current.BaseType;
            }
        }
    }
}
