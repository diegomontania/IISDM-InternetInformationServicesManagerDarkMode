using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal struct ThemeControlSnapshot
    {
        internal ThemeStrategy Strategy;
        internal ThemeState State;
        internal string StateReason;
        internal int PropertyChanges;
        internal int Visits;
        internal bool EventsAttached;
    }

    internal static class ThemeEngine
    {
        private const string IisMainWindowTitle = "Internet Information Services (IIS) Manager";
        private const string DarkModeTitleSuffix = " - Dark Mode";

        private sealed class ThemeControlData
        {
            internal ThemeStrategy Strategy;
            internal ThemeState DefaultState;
            internal ThemeState State;
            internal string DefaultReason;
            internal string StateReason;
            internal int PropertyChanges;
            internal int Visits;
            internal bool EventsAttached;
            internal bool TaskPanelDisabledLabel;
        }

        private static readonly ConditionalWeakTable<Control, ThemeControlData> Records =
            new ConditionalWeakTable<Control, ThemeControlData>();
        private static volatile bool _active = true;

        internal static void Reset()
        {
            _active = true;
        }

        internal static void Deactivate()
        {
            _active = false;
        }

        internal static void ApplyTree(object rootObject, out int applied, out int failures)
        {
            applied = 0;
            failures = 0;
            Control rootControl = rootObject as Control;
            if (rootControl == null)
            {
                return;
            }

            try
            {
                IisDarkToolStripTheme.ApplyGlobal();
                IisVisualColors.TryPatchFrom(rootControl);
                ComplexThemeSupport.DiscoverComponents(rootControl);
            }
            catch
            {
                failures++;
            }

            Queue<Control> queue = new Queue<Control>();
            HashSet<Control> seen = new HashSet<Control>();
            queue.Enqueue(rootControl);
            while (queue.Count > 0 && applied < 2048)
            {
                Control control = queue.Dequeue();
                if (!seen.Add(control))
                {
                    continue;
                }

                ThemeControlData data = null;
                try
                {
                    data = Records.GetValue(control, CreateData);
                    AttachEvents(control, data);
                    data.Visits++;
                    if (ApplyOne(control, data))
                    {
                        data.PropertyChanges++;
                    }
                    if (data.State == ThemeState.Unprocessed
                        || data.State == ThemeState.Failed)
                    {
                        data.State = data.DefaultState;
                        data.StateReason = data.DefaultReason;
                    }
                    applied++;
                }
                catch
                {
                    failures++;
                    if (data != null)
                    {
                        data.State = ThemeState.Failed;
                        data.StateReason = "apply-exception";
                    }
                }

                try
                {
                    foreach (Control child in control.Controls)
                    {
                        queue.Enqueue(child);
                    }
                }
                catch
                {
                    failures++;
                }
            }
        }

        internal static bool TryGetSnapshot(Control control, out ThemeControlSnapshot snapshot)
        {
            snapshot = default(ThemeControlSnapshot);
            if (control == null)
            {
                return false;
            }

            ThemeControlData data;
            if (!Records.TryGetValue(control, out data))
            {
                return false;
            }

            snapshot = new ThemeControlSnapshot
            {
                Strategy = data.Strategy,
                State = data.State,
                StateReason = data.StateReason ?? string.Empty,
                PropertyChanges = data.PropertyChanges,
                Visits = data.Visits,
                EventsAttached = data.EventsAttached
            };
            return true;
        }

        internal static bool EnsureClassified(Control control)
        {
            if (control == null)
            {
                return false;
            }

            Records.GetValue(control, CreateData);
            return true;
        }

        private static ThemeControlData CreateData(Control control)
        {
            ThemeControlData data = new ThemeControlData
            {
                State = ThemeState.Unprocessed,
                StateReason = "not-applied"
            };
            Classify(control, data);
            data.TaskPanelDisabledLabel = IsTaskPanelDisabledLabel(control);
            return data;
        }

        private static bool IsTaskPanelDisabledLabel(Control control)
        {
            Label label = control as Label;
            if (label == null || control is LinkLabel)
            {
                return false;
            }

            Control parent = control.Parent;
            if (parent == null
                || parent.GetType().FullName != "Microsoft.Web.Management.Host.UserInterface.Tasks.TaskPanel")
            {
                return false;
            }

            Color foreground = control.ForeColor;
            int maximum = Math.Max(foreground.R, Math.Max(foreground.G, foreground.B));
            int minimum = Math.Min(foreground.R, Math.Min(foreground.G, foreground.B));
            return maximum - minimum <= 12 && minimum >= 100 && maximum <= 210;
        }

        private static void Classify(Control control, ThemeControlData data)
        {
            Type type = control.GetType();
            string typeName = type.FullName ?? type.Name;
            string ns = type.Namespace ?? string.Empty;

            if (typeName == "System.Windows.Forms.Application+MarshalingControl"
                || typeName == "System.Windows.Forms.Application+ParkingWindow")
            {
                SetDefault(data, ThemeStrategy.Unsupported, ThemeState.Unsupported, "winforms-helper");
                return;
            }

            if (control is ToolStrip)
            {
                SetDefault(data, ThemeStrategy.OwnerDraw, ThemeState.Themed, "toolstrip-renderer");
                return;
            }

            if (control is ListView)
            {
                SetDefault(data, ThemeStrategy.OwnerDraw, ThemeState.Themed, "listview-ownerdraw");
                return;
            }

            if (control is TreeView)
            {
                SetDefault(data, ThemeStrategy.OwnerDraw, ThemeState.Themed, "treeview-ownerdraw");
                return;
            }

            if (control is TabControl)
            {
                SetDefault(data, ThemeStrategy.OwnerDraw, ThemeState.Themed, "tabcontrol-ownerdraw-tabs");
                return;
            }

            if (control is DataGridView)
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "datagridview-styles");
                return;
            }

            if (control is PropertyGrid)
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "propertygrid-palette");
                return;
            }

            if (ns == "System.Windows.Forms.PropertyGridInternal")
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "propertygrid-internal");
                return;
            }

            if (control is ComboBox)
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "combobox-ownerdraw-items");
                return;
            }

            if (control is RichTextBox)
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Partial, "complex-control-phase2");
                return;
            }

            if (ns.StartsWith("Microsoft.Web.Management", StringComparison.Ordinal))
            {
                SetDefault(data, ThemeStrategy.CustomRender, ThemeState.Partial, "iis-custom-render-colortable");
                return;
            }

            if (control is Form
                || control is Panel
                || control is GroupBox
                || control is Label
                || control is LinkLabel
                || control is ButtonBase
                || control is TextBoxBase
                || control is ListBox
                || control is ComboBox
                || control is Splitter
                || control is SplitContainer
                || control is UserControl
                || control is StatusBar)
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "standard-properties");
                return;
            }

            if (ns == "System.Windows.Forms")
            {
                SetDefault(data, ThemeStrategy.Properties, ThemeState.Themed, "generic-winforms-properties");
                return;
            }

            SetDefault(data, ThemeStrategy.Investigate, ThemeState.Investigate, "unknown-control-type");
        }

        private static void SetDefault(
            ThemeControlData data,
            ThemeStrategy strategy,
            ThemeState state,
            string reason)
        {
            data.Strategy = strategy;
            data.DefaultState = state;
            data.DefaultReason = reason;
        }

        private static void AttachEvents(Control control, ThemeControlData data)
        {
            if (data.EventsAttached)
            {
                return;
            }

            data.EventsAttached = true;
            control.ControlAdded += OnControlAdded;
            control.EnabledChanged += OnEnabledChanged;
            control.Enter += OnFocusChanged;
            control.Leave += OnFocusChanged;
            ComplexThemeSupport.AttachPaintHandlers(control);
            RichTextBox richTextBox = control as RichTextBox;
            if (richTextBox != null)
            {
                richTextBox.SelectionChanged += OnSelectionChanged;
            }
        }

        private static void OnControlAdded(object sender, ControlEventArgs e)
        {
            if (!_active || e.Control == null)
            {
                return;
            }

            try
            {
                int applied;
                int failures;
                ApplyTree(e.Control, out applied, out failures);
            }
            catch
            {
                // O evento do WinForms não pode receber exceção do tema.
            }
        }

        private static void OnEnabledChanged(object sender, EventArgs e)
        {
            ReapplyFromEvent(sender);
        }

        private static void OnFocusChanged(object sender, EventArgs e)
        {
            ReapplyFromEvent(sender);
        }

        private static void OnSelectionChanged(object sender, EventArgs e)
        {
            ReapplyFromEvent(sender);
        }

        private static void ReapplyFromEvent(object sender)
        {
            if (!_active)
            {
                return;
            }

            Control control = sender as Control;
            if (control == null)
            {
                return;
            }

            try
            {
                int applied;
                int failures;
                ApplyTree(control, out applied, out failures);
            }
            catch
            {
                // Eventos de interação não podem receber exceção do tema.
            }
        }

        private static bool ApplyOne(Control control, ThemeControlData data)
        {
            bool changed = false;

            if (control is Form && ((Form)control).TopLevel)
            {
                TrySetDarkTitleBar(control.Handle);
                if (TryApplyDarkModeTitle((Form)control))
                {
                    changed = true;
                }
            }

            if (control is ComboBox)
            {
                ComboBox comboBox = (ComboBox)control;
                if (comboBox.FlatStyle != FlatStyle.Flat)
                {
                    comboBox.FlatStyle = FlatStyle.Flat;
                    changed = true;
                }
            }

            if (control is ButtonBase)
            {
                ButtonBase button = (ButtonBase)control;
                if (button.FlatStyle != FlatStyle.Flat)
                {
                    button.FlatStyle = FlatStyle.Flat;
                    changed = true;
                }

                FlatButtonAppearance appearance = button.FlatAppearance;
                if (appearance.BorderSize != 1)
                {
                    appearance.BorderSize = 1;
                    changed = true;
                }

                Color border = button.Focused ? ThemePalette.Accent : ThemePalette.Border;
                if (appearance.BorderColor != border)
                {
                    appearance.BorderColor = border;
                    changed = true;
                }

                if (appearance.MouseOverBackColor != ThemePalette.Hover)
                {
                    appearance.MouseOverBackColor = ThemePalette.Hover;
                    changed = true;
                }

                if (appearance.MouseDownBackColor != ThemePalette.Pressed)
                {
                    appearance.MouseDownBackColor = ThemePalette.Pressed;
                    changed = true;
                }
            }

            if (control is LinkLabel)
            {
                LinkLabel link = (LinkLabel)control;
                if (link.LinkColor != ThemePalette.Accent)
                {
                    link.LinkColor = ThemePalette.Accent;
                    changed = true;
                }

                if (link.ActiveLinkColor != ThemePalette.AccentHover)
                {
                    link.ActiveLinkColor = ThemePalette.AccentHover;
                    changed = true;
                }

                if (link.VisitedLinkColor != ThemePalette.AccentVisited)
                {
                    link.VisitedLinkColor = ThemePalette.AccentVisited;
                    changed = true;
                }

                if (link.DisabledLinkColor != ThemePalette.TextDisabled)
                {
                    link.DisabledLinkColor = ThemePalette.TextDisabled;
                    changed = true;
                }
            }

            bool useSurface = control is ButtonBase
                || control is TextBoxBase
                || control is ListBox
                || control is ListView
                || control is TreeView
                || control is ComboBox
                || control is PropertyGrid
                || control is DataGridView
                || control is ToolStrip;
            Color background = useSurface ? ThemePalette.Surface : ThemePalette.Background;
            if (control is TextBoxBase && control.Focused)
            {
                background = ThemePalette.SurfaceFocused;
            }

            if (control.BackColor != background)
            {
                control.BackColor = background;
                changed = true;
            }

            Color foreground = control.Enabled && !data.TaskPanelDisabledLabel
                ? ThemePalette.Text
                : ThemePalette.TextDisabled;
            if (control.ForeColor != foreground)
            {
                control.ForeColor = foreground;
                changed = true;
            }

            if (ComplexThemeSupport.Apply(control, foreground))
            {
                changed = true;
            }

            if (control is RichTextBox)
            {
                RichTextBox text = (RichTextBox)control;
                if (text.SelectionBackColor != ThemePalette.Selection)
                {
                    text.SelectionBackColor = ThemePalette.Selection;
                    changed = true;
                }

                if (text.SelectionColor != ThemePalette.Text)
                {
                    text.SelectionColor = ThemePalette.Text;
                    changed = true;
                }
            }

            if (control is ToolStrip)
            {
                IisDarkToolStripTheme.Apply((ToolStrip)control, foreground);
            }

            if (control is ListView)
            {
                IisNativeListViewTheme.ApplyHeader((ListView)control);
            }

            return changed;
        }

        private static void TrySetDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int enabled = 1;
                if (NativeWindowApi.DwmSetWindowAttribute(hwnd, 20, ref enabled, 4) == 0)
                {
                    return;
                }

                NativeWindowApi.DwmSetWindowAttribute(hwnd, 19, ref enabled, 4);
            }
            catch
            {
                // A barra de título é opcional nesta prova.
            }
        }

        private static bool TryApplyDarkModeTitle(Form form)
        {
            if (!string.Equals(form.Text, IisMainWindowTitle, StringComparison.Ordinal))
            {
                return false;
            }

            form.Text = IisMainWindowTitle + DarkModeTitleSuffix;
            return true;
        }
    }
}
