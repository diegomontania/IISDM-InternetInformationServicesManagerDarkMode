using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IisDark.Hook
{
    internal static class NativeScrollBarTheme
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowDarkModeForWindow(
            IntPtr hwnd,
            [MarshalAs(UnmanagedType.Bool)] bool allow);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(
            IntPtr hwnd,
            IntPtr updateRect,
            IntPtr updateRegion,
            uint flags);

        private const uint RedrawFlags = 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400;

        private static readonly ConditionalWeakTable<Control, HandleBox> Applied =
            new ConditionalWeakTable<Control, HandleBox>();

        private sealed class HandleBox
        {
            internal IntPtr Handle;
        }

        internal static bool Apply(Control control)
        {
            bool changed = false;
            try
            {
                ScrollBar scrollBar = control as ScrollBar;
                if (scrollBar != null)
                {
                    changed |= ApplyToWindow(scrollBar, "ScrollBar");
                }

                TreeView treeView = control as TreeView;
                if (treeView != null)
                {
                    changed |= ApplyToWindow(treeView, null);
                }

                DataGridView grid = control as DataGridView;
                if (grid != null)
                {
                    foreach (Control child in grid.Controls)
                    {
                        if (child is ScrollBar)
                        {
                            changed |= ApplyToWindow(child, "ScrollBar");
                        }
                    }
                }
            }
            catch
            {
                // A rolagem nativa continua funcional se o tema experimental falhar.
            }

            return changed;
        }

        private static bool ApplyToWindow(Control control, string subIdList)
        {
            try
            {
                if (control.IsDisposed || !control.IsHandleCreated)
                {
                    return false;
                }

                IntPtr handle = control.Handle;
                HandleBox box;
                if (Applied.TryGetValue(control, out box) && box.Handle == handle)
                {
                    return false;
                }

                AllowDarkModeForWindow(handle, true);
                int result = SetWindowTheme(handle, "DarkMode_Explorer", subIdList);
                if (result != 0)
                {
                    return false;
                }

                if (box == null)
                {
                    box = new HandleBox();
                    Applied.Add(control, box);
                }
                box.Handle = handle;
                RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, RedrawFlags);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
