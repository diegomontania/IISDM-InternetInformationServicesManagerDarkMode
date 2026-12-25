using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal static class IisVisualColors
    {
        private const string ManagementUiServiceTypeName =
            "Microsoft.Web.Management.Host.UserInterface.ManagementUIService";
        private static readonly object Gate = new object();
        private static Type _darkTableType;
        private static object _service;
        private static bool _systemEventsAttached;

        internal static void TryPatchFrom(Control root)
        {
            if (root == null)
            {
                return;
            }

            lock (Gate)
            {
                if (_service != null && PatchService(_service))
                {
                    return;
                }

                foreach (Control control in EnumerateControls(root))
                {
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

                        if (value != null
                            && value.GetType().FullName == ManagementUiServiceTypeName)
                        {
                            if (PatchService(value))
                            {
                                _service = value;
                                EnsureSystemEvents();
                                return;
                            }
                        }
                    }
                }
            }
        }

        private static void EnsureSystemEvents()
        {
            if (_systemEventsAttached)
            {
                return;
            }

            _systemEventsAttached = true;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.InstalledFontsChanged += OnInstalledFontsChanged;
        }

        private static void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            RepatchCachedService();
        }

        private static void OnInstalledFontsChanged(object sender, EventArgs e)
        {
            RepatchCachedService();
        }

        private static void OnUserPreferenceChanged(
            object sender,
            UserPreferenceChangedEventArgs e)
        {
            RepatchCachedService();
        }

        private static void RepatchCachedService()
        {
            try
            {
                lock (Gate)
                {
                    if (_service != null)
                    {
                        PatchService(_service);
                    }
                }
            }
            catch
            {
                // Um evento de sistema nunca pode propagar exceção do tema.
            }
        }

        private static bool PatchService(object service)
        {
            try
            {
                Type serviceType = service.GetType();
                FieldInfo colorTableField = serviceType.GetField(
                    "_colorTable",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (colorTableField == null || colorTableField.FieldType == null)
                {
                    return false;
                }

                Type baseType = colorTableField.FieldType;
                if (!baseType.IsAbstract)
                {
                    return false;
                }

                object current = colorTableField.GetValue(service);
                if (current != null
                    && current.GetType().FullName == "IisDark.VisualIisColorTable")
                {
                    return true;
                }

                object darkTable = CreateDarkTable(baseType);
                colorTableField.SetValue(service, darkTable);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static object CreateDarkTable(Type baseType)
        {
            if (_darkTableType == null)
            {
                AssemblyName assemblyName = new AssemblyName("IisDark.VisualIisColors");
                AssemblyBuilder assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(
                    assemblyName,
                    AssemblyBuilderAccess.Run);
                ModuleBuilder module = assembly.DefineDynamicModule("IisDark.VisualIisColors");
                TypeBuilder type = module.DefineType(
                    "IisDark.VisualIisColorTable",
                    TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.BeforeFieldInit,
                    baseType);
                type.DefineDefaultConstructor(MethodAttributes.Public);
                MethodInfo fromArgb = typeof(Color).GetMethod(
                    "FromArgb",
                    new Type[] { typeof(int) });

                foreach (PropertyInfo property in baseType.GetProperties(
                    BindingFlags.Public | BindingFlags.Instance))
                {
                    if (property.GetMethod == null || !property.GetMethod.IsAbstract)
                    {
                        continue;
                    }

                    MethodBuilder getter = type.DefineMethod(
                        "get_" + property.Name,
                        MethodAttributes.Public
                            | MethodAttributes.Virtual
                            | MethodAttributes.Final
                            | MethodAttributes.HideBySig
                            | MethodAttributes.SpecialName,
                        property.PropertyType,
                        Type.EmptyTypes);
                    ILGenerator il = getter.GetILGenerator();
                    il.Emit(OpCodes.Ldc_I4, ResolveColor(property.Name).ToArgb());
                    il.Emit(OpCodes.Call, fromArgb);
                    il.Emit(OpCodes.Ret);
                    type.DefineMethodOverride(getter, property.GetMethod);
                    PropertyBuilder builder = type.DefineProperty(
                        property.Name,
                        PropertyAttributes.None,
                        property.PropertyType,
                        Type.EmptyTypes);
                    builder.SetGetMethod(getter);
                }

                _darkTableType = type.CreateType();
            }

            return Activator.CreateInstance(_darkTableType);
        }

        private static Color ResolveColor(string propertyName)
        {
            switch (propertyName)
            {
                case "Hyperlink":
                    return Color.FromArgb(86, 178, 255);
                case "HyperlinkPressed":
                    return Color.FromArgb(160, 210, 255);
                case "CommandBarButtonPressed":
                    return Color.FromArgb(60, 90, 120);
                case "CommandBarButtonSelected":
                    return Color.FromArgb(50, 70, 90);
                case "CommandBarGradientBegin":
                    return Color.FromArgb(50, 50, 54);
                case "CommandBarGradientEnd":
                    return Color.FromArgb(32, 32, 36);
                case "CommandBarGradientMiddle":
                    return Color.FromArgb(42, 42, 46);
                case "CommandBarBorder":
                case "ContentBorder":
                case "MenuBorder":
                    return Color.FromArgb(75, 75, 80);
                case "CommandBarDragHandle":
                case "CommandBarSeparatorLight":
                    return Color.FromArgb(110, 110, 118);
                case "CommandBarDragHandleShadow":
                case "CommandBarSeparatorDark":
                    return Color.FromArgb(55, 55, 60);
                case "ContentBackgroundGradientBegin":
                    return Color.FromArgb(34, 34, 38);
                case "ContentBackgroundGradientEnd":
                    return Color.FromArgb(24, 24, 27);
                case "ImageMarginGradientBegin":
                case "ImageMarginGradientMiddle":
                case "ImageMarginGradientEnd":
                    return Color.FromArgb(45, 45, 49);
                case "MenuBarGradientBegin":
                    return Color.FromArgb(46, 46, 50);
                case "MenuBarGradientEnd":
                    return Color.FromArgb(32, 32, 36);
                case "OverflowButtonGradientBegin":
                    return Color.FromArgb(48, 48, 52);
                case "OverflowButtonGradientEnd":
                    return Color.FromArgb(35, 35, 39);
                case "PaddingBackColor":
                    return Color.FromArgb(30, 30, 34);
                case "TaskFormProgressDark":
                    return Color.FromArgb(0, 84, 153);
                case "TaskFormProgressLight":
                    return Color.FromArgb(86, 178, 255);
                case "TaskPanelDisabled":
                    return Color.FromArgb(55, 55, 60);
                case "TaskSectionHeader":
                    return Color.FromArgb(58, 58, 65);
                default:
                    return Color.FromArgb(45, 45, 49);
            }
        }

        private static IEnumerable<Control> EnumerateControls(Control root)
        {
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

                yield return control;
                foreach (Control child in control.Controls)
                {
                    queue.Enqueue(child);
                }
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

    internal sealed class IisDarkToolStripColorTable : ProfessionalColorTable
    {
        private static Color Dark(int red, int green, int blue)
        {
            return Color.FromArgb(red, green, blue);
        }

        public override Color ToolStripDropDownBackground => Dark(40, 40, 44);
        public override Color ToolStripGradientBegin => Dark(46, 46, 50);
        public override Color ToolStripGradientMiddle => Dark(40, 40, 44);
        public override Color ToolStripGradientEnd => Dark(32, 32, 36);
        public override Color MenuStripGradientBegin => Dark(48, 48, 52);
        public override Color MenuStripGradientEnd => Dark(34, 34, 38);
        public override Color StatusStripGradientBegin => Dark(42, 42, 46);
        public override Color StatusStripGradientEnd => Dark(32, 32, 36);
        public override Color ImageMarginGradientBegin => Dark(45, 45, 49);
        public override Color ImageMarginGradientMiddle => Dark(45, 45, 49);
        public override Color ImageMarginGradientEnd => Dark(45, 45, 49);
        public override Color ImageMarginRevealedGradientBegin => Dark(52, 52, 57);
        public override Color ImageMarginRevealedGradientMiddle => Dark(52, 52, 57);
        public override Color ImageMarginRevealedGradientEnd => Dark(52, 52, 57);
        public override Color MenuBorder => Dark(80, 80, 86);
        public override Color MenuItemBorder => Dark(80, 80, 86);
        public override Color ToolStripBorder => Dark(64, 64, 69);
        public override Color MenuItemSelected => Dark(50, 70, 90);
        public override Color MenuItemPressedGradientBegin => Dark(50, 70, 90);
        public override Color MenuItemPressedGradientMiddle => Dark(50, 70, 90);
        public override Color MenuItemPressedGradientEnd => Dark(50, 70, 90);
        public override Color MenuItemSelectedGradientBegin => Dark(50, 70, 90);
        public override Color MenuItemSelectedGradientEnd => Dark(50, 70, 90);
        public override Color ButtonSelectedBorder => Dark(80, 100, 120);
        public override Color ButtonSelectedGradientBegin => Dark(50, 70, 90);
        public override Color ButtonSelectedGradientMiddle => Dark(50, 70, 90);
        public override Color ButtonSelectedGradientEnd => Dark(50, 70, 90);
        public override Color ButtonSelectedHighlight => Dark(60, 85, 105);
        public override Color ButtonSelectedHighlightBorder => Dark(80, 100, 120);
        public override Color ButtonPressedBorder => Dark(85, 115, 140);
        public override Color ButtonPressedGradientBegin => Dark(60, 90, 120);
        public override Color ButtonPressedGradientMiddle => Dark(60, 90, 120);
        public override Color ButtonPressedGradientEnd => Dark(60, 90, 120);
        public override Color ButtonPressedHighlight => Dark(55, 80, 105);
        public override Color ButtonPressedHighlightBorder => Dark(85, 115, 140);
        public override Color ButtonCheckedGradientBegin => Dark(52, 76, 98);
        public override Color ButtonCheckedGradientMiddle => Dark(52, 76, 98);
        public override Color ButtonCheckedGradientEnd => Dark(52, 76, 98);
        public override Color ButtonCheckedHighlight => Dark(60, 85, 105);
        public override Color ButtonCheckedHighlightBorder => Dark(80, 100, 120);
        public override Color CheckBackground => Dark(45, 45, 49);
        public override Color CheckPressedBackground => Dark(60, 90, 120);
        public override Color CheckSelectedBackground => Dark(50, 70, 90);
        public override Color GripDark => Dark(60, 60, 65);
        public override Color GripLight => Dark(90, 90, 96);
        public override Color OverflowButtonGradientBegin => Dark(48, 48, 52);
        public override Color OverflowButtonGradientMiddle => Dark(42, 42, 46);
        public override Color OverflowButtonGradientEnd => Dark(35, 35, 39);
        public override Color SeparatorDark => Dark(60, 60, 65);
        public override Color SeparatorLight => Dark(90, 90, 96);
        public override Color RaftingContainerGradientBegin => Dark(40, 40, 44);
        public override Color RaftingContainerGradientEnd => Dark(30, 30, 34);
        public override Color ToolStripPanelGradientBegin => Dark(40, 40, 44);
        public override Color ToolStripPanelGradientEnd => Dark(30, 30, 34);
        public override Color ToolStripContentPanelGradientBegin => Dark(40, 40, 44);
        public override Color ToolStripContentPanelGradientEnd => Dark(30, 30, 34);
    }

    internal sealed class IisDarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Image BackArrowEnabled = CreateNavigationArrow(true, true);
        private static readonly Bitmap BackArrowDisabled = CreateNavigationArrow(true, false);
        private static readonly Bitmap ForwardArrowEnabled = CreateNavigationArrow(false, true);
        private static readonly Bitmap ForwardArrowDisabled = CreateNavigationArrow(false, false);

        internal IisDarkToolStripRenderer()
            : base(new IisDarkToolStripColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            try
            {
                if (e.Item != null)
                {
                    e.TextColor = e.Item.Enabled
                        ? ThemePalette.Text
                        : ThemePalette.TextDisabled;
                }

                base.OnRenderItemText(e);
            }
            catch
            {
                // O desenho padrão do renderer continua disposto como fallback.
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            try
            {
                if (e.Item != null)
                {
                    e.ArrowColor = e.Item.Enabled
                        ? ThemePalette.Text
                        : ThemePalette.TextDisabled;
                }

                base.OnRenderArrow(e);
            }
            catch
            {
                // A seta padrão do renderer continua disposta como fallback.
            }
        }

        internal static bool IsNavigationButton(ToolStripItem item)
        {
            return item != null
                && (item.Name == "_backButton" || item.Name == "_forwardButton");
        }

        internal static Image NavigationImage(ToolStripItem item)
        {
            bool back = item != null && item.Name == "_backButton";
            if (item != null && item.Enabled)
            {
                return back ? BackArrowEnabled : ForwardArrowEnabled;
            }

            return back ? (Image)BackArrowDisabled : ForwardArrowDisabled;
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            try
            {
                if (IsNavigationButton(e.Item))
                {
                    e.Graphics.DrawImage(NavigationImage(e.Item), e.ImageRectangle);
                    return;
                }
            }
            catch
            {
                // A imagem padrão do item continua como fallback.
            }

            base.OnRenderItemImage(e);
        }

        private static Bitmap CreateNavigationArrow(bool back, bool enabled)
        {
            Bitmap bitmap = new Bitmap(16, 16);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen pen = new Pen(
                enabled ? ThemePalette.Text : ThemePalette.TextDisabled,
                1.7f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                Point[] points = back
                    ? new[] { new Point(10, 3), new Point(4, 8), new Point(10, 13) }
                    : new[] { new Point(6, 3), new Point(12, 8), new Point(6, 13) };
                graphics.DrawLines(pen, points);
            }

            return bitmap;
        }
    }

    internal static class IisDarkToolStripTheme
    {
        private static readonly IisDarkToolStripRenderer SharedRenderer =
            new IisDarkToolStripRenderer();

        internal static void Apply(ToolStrip strip, Color foreground)
        {
            if (strip == null)
            {
                return;
            }

            try
            {
                if (!ReferenceEquals(strip.Renderer, SharedRenderer))
                {
                    strip.Renderer = SharedRenderer;
                }
            }
            catch
            {
                // O controle nativo pode recusar um renderer gerenciado.
            }

            try
            {
                strip.BackColor = ThemePalette.ToolStripBackground;
                strip.ForeColor = foreground;
            }
            catch
            {
                // A cor do renderer continua valendo.
            }

            foreach (ToolStripItem item in strip.Items)
            {
                try
                {
                    item.ForeColor = foreground;
                    if (IisDarkToolStripRenderer.IsNavigationButton(item))
                    {
                        if (item.Image == null)
                        {
                            item.Image = IisDarkToolStripRenderer.NavigationImage(item);
                        }
                        item.ImageScaling = ToolStripItemImageScaling.None;
                    }
                }
                catch
                {
                    // Alguns itens são desenhados inteiramente pelo renderer.
                }
            }
        }

        internal static void ApplyGlobal()
        {
            try
            {
                if (!ReferenceEquals(ToolStripManager.Renderer, SharedRenderer))
                {
                    ToolStripManager.Renderer = SharedRenderer;
                }
            }
            catch
            {
                // O renderer por controle ainda pode ser aplicado.
            }
        }
    }

    internal static class IisNativeListViewTheme
    {
        private static readonly ConditionalWeakTable<ListView, object> Attached =
            new ConditionalWeakTable<ListView, object>();
        private static readonly ConditionalWeakTable<ListView, object> Pending =
            new ConditionalWeakTable<ListView, object>();
        private static readonly object Marker = new object();
        private const uint LvmGetHeader = 0x101F;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr windowHandle,
            string subAppName,
            string subIdList);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr windowHandle,
            uint message,
            IntPtr wParam,
            IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(
            IntPtr windowHandle,
            out NativeRect rectangle);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        internal static void ApplyHeader(ListView listView)
        {
            if (listView == null || listView.IsDisposed)
            {
                return;
            }

            object marker;
            if (Attached.TryGetValue(listView, out marker))
            {
                ScheduleStretch(listView);
                return;
            }

            if (Pending.TryGetValue(listView, out marker))
            {
                return;
            }

            try
            {
                Pending.Add(listView, Marker);
                listView.BeginInvoke((MethodInvoker)delegate
                {
                    Enable(listView);
                });
            }
            catch
            {
                // Se a janela ainda não tem loop, a próxima aplicação tenta de novo.
                try
                {
                    Pending.Remove(listView);
                }
                catch
                {
                }
            }
        }

        private static void Enable(ListView listView)
        {
            if (listView.IsDisposed || listView.Disposing)
            {
                return;
            }

            object marker;
            try
            {
                if (!Attached.TryGetValue(listView, out marker))
                {
                    listView.DrawColumnHeader += OnDrawColumnHeader;
                    listView.DrawItem += OnDrawItem;
                    listView.DrawSubItem += OnDrawSubItem;
                    Attached.Add(listView, Marker);
                    listView.OwnerDraw = true;
                }

                IntPtr header = SendMessage(
                    listView.Handle,
                    LvmGetHeader,
                    IntPtr.Zero,
                    IntPtr.Zero);
                if (header != IntPtr.Zero)
                {
                    SetWindowTheme(header, "DarkMode_ItemsView", null);
                }

                ScheduleStretch(listView);
                listView.Invalidate();
            }
            catch
            {
                // O cabeçalho continua com o tema padrão se a API falhar.
            }
        }

        private static void ScheduleStretch(ListView listView)
        {
            if (listView.IsDisposed || listView.Disposing || listView.Columns.Count == 0)
            {
                return;
            }

            try
            {
                IntPtr header = SendMessage(
                    listView.Handle,
                    LvmGetHeader,
                    IntPtr.Zero,
                    IntPtr.Zero);
                NativeRect rectangle;
                if (header == IntPtr.Zero || !GetClientRect(header, out rectangle))
                {
                    return;
                }

                int used = 0;
                for (int index = 0; index < listView.Columns.Count - 1; index++)
                {
                    used += listView.Columns[index].Width;
                }

                int desiredWidth = rectangle.Right - used;
                if (desiredWidth <= listView.Columns[listView.Columns.Count - 1].Width)
                {
                    return;
                }

                ListView captured = listView;
                captured.BeginInvoke((MethodInvoker)delegate
                {
                    if (captured.IsDisposed || captured.Columns.Count == 0)
                    {
                        return;
                    }
                    int currentUsed = 0;
                    for (int index = 0; index < captured.Columns.Count - 1; index++)
                    {
                        currentUsed += captured.Columns[index].Width;
                    }
                    int target = captured.ClientSize.Width - currentUsed;
                    if (target > captured.Columns[captured.Columns.Count - 1].Width)
                    {
                        captured.Columns[captured.Columns.Count - 1].Width = target;
                    }
                });
            }
            catch
            {
                // Mantém a largura definida pelo IIS se não for possível ajustar.
            }
        }

        private static void OnDrawItem(
            object sender,
            DrawListViewItemEventArgs e)
        {
            try
            {
            ListView listView = sender as ListView;
            if (listView == null || e.Item == null || listView.View != View.Details)
            {
                e.DrawDefault = true;
                return;
            }

            bool grayed = !listView.Enabled
                || (e.State & ListViewItemStates.Grayed) != 0;
            Color background = e.Item.Selected
                ? ThemePalette.Selection
                : ((e.State & ListViewItemStates.Hot) != 0
                    ? ThemePalette.Hover
                    : ThemePalette.Surface);
            Color foreground = grayed ? ThemePalette.TextDisabled : ThemePalette.Text;
            using (SolidBrush backgroundBrush = new SolidBrush(background))
            {
                e.Graphics.FillRectangle(backgroundBrush, e.Bounds);
            }

            int count = e.Item.SubItems.Count;
            int columnLeft = e.Bounds.Left;
            for (int index = 0; index < count; index++)
            {
                ListViewItem.ListViewSubItem subItem = e.Item.SubItems[index];
                int columnWidth = index < listView.Columns.Count
                    ? listView.Columns[index].Width
                    : subItem.Bounds.Width;
                Rectangle bounds = new Rectangle(
                    columnLeft,
                    e.Bounds.Top,
                    columnWidth,
                    e.Bounds.Height);
                columnLeft += columnWidth;
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    continue;
                }

                int textLeft = bounds.Left + 4;
                if (index == 0)
                {
                    Image image = ResolveItemImage(e.Item);
                    if (image != null)
                    {
                        try
                        {
                            int top = bounds.Top + Math.Max(0, (bounds.Height - image.Height) / 2);
                            e.Graphics.DrawImage(image, new Rectangle(bounds.Left + 2, top, image.Width, image.Height));
                            textLeft = bounds.Left + image.Width + 6;
                        }
                        catch
                        {
                            // O texto continua sendo desenhado mesmo se o ícone falhar.
                        }
                    }
                }

                Rectangle textBounds = new Rectangle(
                    textLeft,
                    bounds.Top,
                    Math.Max(0, bounds.Right - textLeft - 4),
                    bounds.Height);
                if (textBounds.Width <= 0)
                {
                    continue;
                }

                TextFormatFlags flags = TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.SingleLine;
                HorizontalAlignment alignment = HorizontalAlignment.Left;
                if (index < listView.Columns.Count)
                {
                    alignment = listView.Columns[index].TextAlign;
                }
                if (alignment == HorizontalAlignment.Center)
                {
                    flags &= ~TextFormatFlags.Left;
                    flags |= TextFormatFlags.HorizontalCenter;
                }
                else if (alignment == HorizontalAlignment.Right)
                {
                    flags &= ~TextFormatFlags.Left;
                    flags |= TextFormatFlags.Right;
                }

                Font font = subItem.Font ?? e.Item.Font ?? listView.Font;
                TextRenderer.DrawText(
                    e.Graphics,
                    subItem.Text ?? string.Empty,
                    font,
                    textBounds,
                    foreground,
                    flags);
            }

            if ((e.State & ListViewItemStates.Focused) != 0)
            {
                ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, foreground, background);
            }
            }
            catch
            {
                e.DrawDefault = true;
            }
        }

        private static void OnDrawSubItem(
            object sender,
            DrawListViewSubItemEventArgs e)
        {
            // A linha completa (inclusive todas as colunas e o ícone) é desenhada em OnDrawItem.
        }

        private static Image ResolveItemImage(ListViewItem item)
        {
            try
            {
                if (item == null || item.ImageList == null)
                {
                    return null;
                }

                if (!string.IsNullOrEmpty(item.ImageKey))
                {
                    return item.ImageList.Images[item.ImageKey];
                }

                if (item.ImageIndex >= 0 && item.ImageIndex < item.ImageList.Images.Count)
                {
                    return item.ImageList.Images[item.ImageIndex];
                }
            }
            catch
            {
                // Um ImageList sem imagem não deve impedir o desenho da linha.
            }

            return null;
        }

        private static void OnDrawColumnHeader(
            object sender,
            DrawListViewColumnHeaderEventArgs e)
        {
            ListView listView = sender as ListView;
            if (listView != null)
            {
                ScheduleStretch(listView);
            }
            bool enabled = listView == null || listView.Enabled;
            Color background = (e.State & ListViewItemStates.Hot) != 0
                ? ThemePalette.Hover
                : ThemePalette.SurfaceRaised;
            Color foreground = enabled ? ThemePalette.Text : ThemePalette.TextDisabled;
            Color separator = ThemePalette.Border;
            using (SolidBrush brush = new SolidBrush(background))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            using (Pen pen = new Pen(separator))
            {
                e.Graphics.DrawLine(
                    pen,
                    e.Bounds.Right - 1,
                    e.Bounds.Top,
                    e.Bounds.Right - 1,
                    e.Bounds.Bottom);
            }

            TextFormatFlags flags =
                TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine;
            if (e.Header.TextAlign == HorizontalAlignment.Center)
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            else if (e.Header.TextAlign == HorizontalAlignment.Right)
            {
                flags |= TextFormatFlags.Right;
            }
            else
            {
                flags |= TextFormatFlags.Left;
            }

            Rectangle textBounds = e.Bounds;
            textBounds.X += 4;
            textBounds.Width -= 8;
            TextRenderer.DrawText(
                e.Graphics,
                e.Header.Text,
                e.Font,
                textBounds,
                foreground,
                flags);
        }

    }
}
