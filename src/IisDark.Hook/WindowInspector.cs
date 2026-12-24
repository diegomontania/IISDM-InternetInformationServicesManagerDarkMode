using System;
using System.Runtime.InteropServices;
using System.Text;

namespace IisDark.Hook
{
    internal sealed class WindowSnapshot
    {
        internal IntPtr Hwnd { get; set; }

        internal uint ProcessId { get; set; }

        internal uint ThreadId { get; set; }

        internal string ClassName { get; set; }

        internal string Title { get; set; }

        internal bool TitleRetrieved { get; set; }

        internal IntPtr Parent { get; set; }

        internal IntPtr Owner { get; set; }
    }

    internal static class WindowInspector
    {
        private const int ClassNameCapacity = 256;
        private const int TitleCapacity = 1024;
        private const uint TitleTimeoutMilliseconds = 100;

        internal static bool TryCapture(IntPtr hwnd, out WindowSnapshot snapshot, out string error)
        {
            snapshot = null;
            error = null;

            if (hwnd == IntPtr.Zero)
            {
                error = "HWND nulo.";
                return false;
            }

            try
            {
                if (!NativeWindowApi.IsWindow(hwnd))
                {
                    error = "A janela não existe mais.";
                    return false;
                }

                uint processId;
                uint threadId = NativeWindowApi.GetWindowThreadProcessId(hwnd, out processId);
                if (threadId == 0)
                {
                    error = "GetWindowThreadProcessId retornou 0.";
                    return false;
                }

                StringBuilder className = new StringBuilder(ClassNameCapacity);
                int classLength = NativeWindowApi.GetClassName(hwnd, className, className.Capacity);
                if (classLength == 0)
                {
                    error = "GetClassName falhou: " + Marshal.GetLastWin32Error();
                    return false;
                }

                StringBuilder title = new StringBuilder(TitleCapacity);
                bool titleRetrieved = RetrieveTitle(hwnd, title);
                IntPtr parent = NativeWindowApi.GetAncestor(hwnd, NativeWindowApi.GaParent);
                IntPtr owner = NativeWindowApi.GetWindow(hwnd, NativeWindowApi.GwOwner);

                if (!NativeWindowApi.IsWindow(hwnd))
                {
                    error = "A janela foi destruída durante a consulta.";
                    return false;
                }

                snapshot = new WindowSnapshot
                {
                    Hwnd = hwnd,
                    ProcessId = processId,
                    ThreadId = threadId,
                    ClassName = className.ToString(),
                    Title = title.ToString(),
                    TitleRetrieved = titleRetrieved,
                    Parent = parent,
                    Owner = owner
                };
                return true;
            }
            catch (Exception exception)
            {
                error = "Falha ao consultar janela: " + exception.Message;
                return false;
            }
        }

        private static bool RetrieveTitle(IntPtr hwnd, StringBuilder title)
        {
            IntPtr result;
            IntPtr sent = NativeWindowApi.SendMessageTimeout(
                hwnd,
                NativeWindowApi.WmGetText,
                new IntPtr(title.Capacity),
                title,
                NativeWindowApi.SmtoBlock | NativeWindowApi.SmtoAbortIfHung,
                TitleTimeoutMilliseconds,
                out result);
            return sent != IntPtr.Zero;
        }
    }
}
