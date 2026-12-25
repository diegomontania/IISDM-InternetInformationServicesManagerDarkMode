using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal static class ComplexThemeSupport
    {
        internal static bool Apply(Control control, Color foreground)
        {
            bool changed = false;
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
