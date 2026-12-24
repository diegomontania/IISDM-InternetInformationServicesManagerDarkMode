using System;
using System.Runtime.InteropServices;
using System.Text;

namespace IisDark.Diagnostics
{
    internal static class NativeMethods
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const int ErrorInsufficientBuffer = 122;

        [DllImport("kernel32.dll")]
        internal static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll")]
        internal static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageNameW(
            IntPtr hProcess,
            uint dwFlags,
            StringBuilder lpExeName,
            ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        internal static string TryGetCurrentProcessPath()
        {
            int errorCode;
            return TryQueryImagePath(GetCurrentProcess(), out errorCode);
        }

        internal static bool TryGetProcessPath(int processId, out string imagePath, out int errorCode)
        {
            imagePath = null;
            errorCode = 0;

            IntPtr processHandle = OpenProcess(ProcessQueryLimitedInformation, false, unchecked((uint)processId));
            if (processHandle == IntPtr.Zero)
            {
                errorCode = Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                imagePath = TryQueryImagePath(processHandle, out errorCode);
                return imagePath != null;
            }
            finally
            {
                CloseHandle(processHandle);
            }
        }

        private static string TryQueryImagePath(IntPtr processHandle, out int errorCode)
        {
            errorCode = 0;
            uint capacity = 1024;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                StringBuilder path = new StringBuilder((int)capacity);
                uint size = capacity;
                if (QueryFullProcessImageNameW(processHandle, 0, path, ref size))
                {
                    return path.ToString();
                }

                errorCode = Marshal.GetLastWin32Error();
                if (errorCode == ErrorInsufficientBuffer && size > capacity)
                {
                    capacity = size + 1;
                    continue;
                }

                return null;
            }

            return null;
        }
    }
}
