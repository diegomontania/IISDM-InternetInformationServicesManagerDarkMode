using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using IisDark.Diagnostics;

namespace IisDark.Hook
{
    internal enum ControlBridgeMode
    {
        Off,
        AtCreation,
        Deferred,
        Timing
    }

    internal sealed class ControlBridgeReport
    {
        internal string EventName;
        internal string[] Pairs;
    }

    internal static class ControlBridge
    {
        private const string ModeEnvironmentVariable = "IISDARK_CONTROL_BRIDGE";
        private const int MaxDiscoveryAttempts = 12;
        private const int TimingMaxMessages = 32;
        private const string DispatchMessageName = "IisDark.ControlBridge.Dispatch";
        private static readonly object MessageHooksLock = new object();
        private static readonly Dictionary<uint, IntPtr> MessageHooks = new Dictionary<uint, IntPtr>();
        private static readonly NativeWindowApi.SubclassProc SharedSubclassProc =
            new NativeWindowApi.SubclassProc(SubclassCallback);
        private static readonly NativeWindowApi.GetMsgProc SharedGetMessageProc =
            new NativeWindowApi.GetMsgProc(GetMessageCallback);
        private static readonly NativeWindowApi.CallWndProc SharedCallWndProc =
            new NativeWindowApi.CallWndProc(CallWndProcCallback);
        private static readonly object CallWndHooksLock = new object();
        private static readonly Dictionary<uint, IntPtr> CallWndHooks =
            new Dictionary<uint, IntPtr>();
        private static readonly UIntPtr SubclassId = new UIntPtr(0x49445333u);
        private static readonly ConcurrentDictionary<IntPtr, ProbeState> ProbesByHwnd =
            new ConcurrentDictionary<IntPtr, ProbeState>();
        private static readonly ConcurrentDictionary<long, ProbeState> ProbesById =
            new ConcurrentDictionary<long, ProbeState>();
        private static readonly ConcurrentDictionary<uint, ConcurrentQueue<PendingClassification>> PendingByThread =
            new ConcurrentDictionary<uint, ConcurrentQueue<PendingClassification>>();
        private static readonly ConcurrentDictionary<IntPtr, byte> PendingWindows =
            new ConcurrentDictionary<IntPtr, byte>();
        private static readonly ConcurrentDictionary<IntPtr, byte> ClassifiedWindows =
            new ConcurrentDictionary<IntPtr, byte>();
        private static readonly ConcurrentDictionary<IntPtr, TimingState> TimingStates =
            new ConcurrentDictionary<IntPtr, TimingState>();

        private static ConcurrentQueue<ControlBridgeReport> _reports =
            new ConcurrentQueue<ControlBridgeReport>();
        private static ControlBridgeMode _mode;
        private static uint _dispatchMessage;
        private static long _nextProbeId;
        private static int _callbackErrors;
        private static int _reentrantCallbacks;
        private static int _callbacksInFlight;
        private static int _subclassCallbackCount;
        private static int _subclassMessageCount;
        private static int _discoveryAttempts;
        private static int _shuttingDown;

        [ThreadStatic]
        private static bool _insideSubclassCallback;

        [ThreadStatic]
        private static bool _insideGetMessageCallback;

        [ThreadStatic]
        private static bool _insideCallWndProcCallback;

        internal static ControlBridgeMode Mode
        {
            get { return _mode; }
        }

        internal static bool InstallsAtCreation
        {
            get { return _mode == ControlBridgeMode.AtCreation; }
        }

        internal static void Reset()
        {
            _mode = ControlBridgeMode.Off;
            _dispatchMessage = 0;
            _nextProbeId = 0;
            _callbackErrors = 0;
            _reentrantCallbacks = 0;
            _callbacksInFlight = 0;
            _subclassCallbackCount = 0;
            _subclassMessageCount = 0;
            _discoveryAttempts = 0;
            _shuttingDown = 0;
            _reports = new ConcurrentQueue<ControlBridgeReport>();
            ProbesByHwnd.Clear();
            ProbesById.Clear();
            PendingByThread.Clear();
            PendingWindows.Clear();
            ClassifiedWindows.Clear();
            TimingStates.Clear();
            lock (MessageHooksLock)
            {
                MessageHooks.Clear();
            }
            lock (CallWndHooksLock)
            {
                CallWndHooks.Clear();
            }

            string configured = Environment.GetEnvironmentVariable(ModeEnvironmentVariable);
            Environment.SetEnvironmentVariable(ModeEnvironmentVariable, null);
            if (string.IsNullOrEmpty(configured)
                || configured.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (configured.Equals("cbt", StringComparison.OrdinalIgnoreCase))
            {
                _mode = ControlBridgeMode.AtCreation;
            }
            else if (configured.Equals("late", StringComparison.OrdinalIgnoreCase))
            {
                _mode = ControlBridgeMode.Deferred;
            }
            else if (configured.Equals("timing", StringComparison.OrdinalIgnoreCase))
            {
                _mode = ControlBridgeMode.Timing;
            }
            else
            {
                EnqueueReport(
                    "control-bridge-error",
                    "step", "configuration",
                    "errorMessage", "Valor desconhecido em " + ModeEnvironmentVariable + ": " + configured);
                return;
            }

            uint registered = NativeWindowApi.RegisterWindowMessage(DispatchMessageName);
            _dispatchMessage = registered != 0 ? registered : 0x8000u + 0x4D33u;
            EnqueueReport(
                "control-bridge-started",
                "mode", ModeName(),
                "maxDiscoveryAttempts", MaxDiscoveryAttempts.ToString(CultureInfo.InvariantCulture),
                "dispatchMessage", "0x" + _dispatchMessage.ToString("X4", CultureInfo.InvariantCulture));
        }

        internal static void TryInstallAtCreate(
            IntPtr hwnd,
            uint threadId,
            string className,
            string title)
        {
            if (Volatile.Read(ref _shuttingDown) != 0 || !IsWindowsFormsClass(className))
            {
                return;
            }

            if (NativeMethods.GetCurrentThreadId() != threadId)
            {
                Interlocked.Increment(ref _callbackErrors);
                return;
            }

            if (_mode == ControlBridgeMode.Timing)
            {
                RegisterTimingState(hwnd, threadId, className, title);
                return;
            }

            if (_mode != ControlBridgeMode.AtCreation)
            {
                return;
            }

            TryInstallProbe(hwnd, threadId, className, title, "hcbt-create", false, Environment.TickCount);
        }

        internal static void ObserveWindow(
            IntPtr hwnd,
            uint threadId,
            string className,
            string title,
            IntPtr parent)
        {
            ProbeState existing;
            if (ProbesByHwnd.TryGetValue(hwnd, out existing))
            {
                if (!string.IsNullOrEmpty(className))
                {
                    existing.ClassName = className;
                }

                if (!string.IsNullOrEmpty(title))
                {
                    existing.Title = title;
                }

                if (parent != IntPtr.Zero)
                {
                    existing.IsChild = parent != NativeWindowApi.GetDesktopWindow();
                }
            }

            TimingState timing;
            if (TimingStates.TryGetValue(hwnd, out timing))
            {
                if (!string.IsNullOrEmpty(className))
                {
                    timing.ClassName = className;
                }

                if (!string.IsNullOrEmpty(title))
                {
                    timing.Title = title;
                }

                if (parent != IntPtr.Zero)
                {
                    timing.IsChild = parent != NativeWindowApi.GetDesktopWindow();
                }
            }

            if (_mode == ControlBridgeMode.Off
                || hwnd == IntPtr.Zero
                || threadId == 0
                || Volatile.Read(ref _shuttingDown) != 0)
            {
                return;
            }

            if (_mode == ControlBridgeMode.Timing)
            {
                return;
            }

            if (ClassifiedWindows.ContainsKey(hwnd))
            {
                return;
            }

            if (!PendingWindows.TryAdd(hwnd, 0))
            {
                return;
            }

            if (!EnsureMessageHookForThread(threadId))
            {
                byte ignored;
                PendingWindows.TryRemove(hwnd, out ignored);
                return;
            }

            ConcurrentQueue<PendingClassification> queue = PendingByThread.GetOrAdd(
                threadId,
                key => new ConcurrentQueue<PendingClassification>());
            queue.Enqueue(new PendingClassification
            {
                Hwnd = hwnd,
                ThreadId = threadId,
                ClassName = className ?? string.Empty,
                Title = title ?? string.Empty,
                ObservedTick = Environment.TickCount
            });

            if (!NativeWindowApi.PostThreadMessage(threadId, _dispatchMessage, IntPtr.Zero, IntPtr.Zero))
            {
                int threadMessageError = Marshal.GetLastWin32Error();
                if (!NativeWindowApi.PostMessage(hwnd, _dispatchMessage, IntPtr.Zero, IntPtr.Zero))
                {
                    EnqueueReport(
                        "control-bridge-error",
                        "step", "post-dispatch",
                        "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                        "win32Error", threadMessageError.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        internal static void OnWindowDestroyed(IntPtr hwnd)
        {
            if (_mode == ControlBridgeMode.Off)
            {
                return;
            }

            byte ignored;
            ClassifiedWindows.TryRemove(hwnd, out ignored);
            PendingWindows.TryRemove(hwnd, out ignored);
            TimingState timing;
            if (TimingStates.TryGetValue(hwnd, out timing))
            {
                timing.Completed = true;
            }
        }

        internal static void CollectCompleted(bool force)
        {
            if (_mode == ControlBridgeMode.Off)
            {
                return;
            }

            foreach (KeyValuePair<IntPtr, ProbeState> entry in ProbesByHwnd)
            {
                ProbeState state = entry.Value;
                bool stillExists = NativeWindowApi.IsWindow(state.Hwnd);
                if (!force && !state.Completed && stillExists)
                {
                    continue;
                }

                ProbeState removed;
                if (!ProbesByHwnd.TryRemove(entry.Key, out removed))
                {
                    continue;
                }

                ProbeState ignored;
                bool retained = force && stillExists && removed.InstallSuccess && !removed.Completed;
                if (!retained)
                {
                    ProbesById.TryRemove(removed.ProbeId, out ignored);
                }

                EnqueueProbeSummary(removed, stillExists, retained);
            }

            CollectTimingStates(force);
        }

        internal static void Shutdown()
        {
            if (_mode == ControlBridgeMode.Off
                || Interlocked.Exchange(ref _shuttingDown, 1) != 0)
            {
                return;
            }

            List<KeyValuePair<uint, IntPtr>> registrations =
                new List<KeyValuePair<uint, IntPtr>>();
            lock (MessageHooksLock)
            {
                registrations.AddRange(MessageHooks);
                MessageHooks.Clear();
            }

            foreach (KeyValuePair<uint, IntPtr> registration in registrations)
            {
                bool removed = false;
                int removeError = 0;
                try
                {
                    removed = NativeWindowApi.UnhookWindowsHookEx(registration.Value);
                    if (!removed)
                    {
                        removeError = Marshal.GetLastWin32Error();
                    }
                }
                catch
                {
                    removed = false;
                }

                EnqueueReport(
                    "control-message-hook-removed",
                    "threadId", registration.Key.ToString(CultureInfo.InvariantCulture),
                    "reason", "shutdown",
                    "success", removed.ToString(),
                    "win32Error", removeError.ToString(CultureInfo.InvariantCulture));
            }

            for (int attempt = 0; attempt < 100 && Volatile.Read(ref _callbacksInFlight) != 0; attempt++)
            {
                Thread.Sleep(10);
            }

            List<KeyValuePair<uint, IntPtr>> callWndHooks =
                new List<KeyValuePair<uint, IntPtr>>();
            lock (CallWndHooksLock)
            {
                callWndHooks.AddRange(CallWndHooks);
                CallWndHooks.Clear();
            }

            foreach (KeyValuePair<uint, IntPtr> registration in callWndHooks)
            {
                bool removed = false;
                int removeError = 0;
                try
                {
                    removed = NativeWindowApi.UnhookWindowsHookEx(registration.Value);
                    if (!removed)
                    {
                        removeError = Marshal.GetLastWin32Error();
                    }
                }
                catch
                {
                    removed = false;
                }

                EnqueueReport(
                    "control-callwnd-hook-removed",
                    "threadId", registration.Key.ToString(CultureInfo.InvariantCulture),
                    "reason", "shutdown",
                    "success", removed.ToString(),
                    "win32Error", removeError.ToString(CultureInfo.InvariantCulture));
            }

            CollectCompleted(true);
            EnqueueReport(
                "control-bridge-stopped",
                "mode", ModeName(),
                "messageHooksRemaining", MessageHooks.Count.ToString(CultureInfo.InvariantCulture),
                "callWndHooksRemaining", CallWndHooks.Count.ToString(CultureInfo.InvariantCulture),
                "probesRemaining", ProbesByHwnd.Count.ToString(CultureInfo.InvariantCulture),
                "probeStatesRetained", ProbesById.Count.ToString(CultureInfo.InvariantCulture),
                "callbackErrors", Volatile.Read(ref _callbackErrors).ToString(CultureInfo.InvariantCulture),
                "reentrantCallbacks", Volatile.Read(ref _reentrantCallbacks).ToString(CultureInfo.InvariantCulture),
                "callbacksInFlight", Volatile.Read(ref _callbacksInFlight).ToString(CultureInfo.InvariantCulture),
                "subclassCallbackCount", Volatile.Read(ref _subclassCallbackCount).ToString(CultureInfo.InvariantCulture),
                "subclassMessageCount", Volatile.Read(ref _subclassMessageCount).ToString(CultureInfo.InvariantCulture),
                "discoveryAttempts", Volatile.Read(ref _discoveryAttempts).ToString(CultureInfo.InvariantCulture));
            PendingByThread.Clear();
            PendingWindows.Clear();
        }

        internal static void DrainReports(Action<string, string[]> log)
        {
            ControlBridgeReport report;
            while (_reports.TryDequeue(out report))
            {
                try
                {
                    log(report.EventName, report.Pairs);
                }
                catch
                {
                    // Diagnóstico nunca deve escapar para os hooks.
                }
            }
        }

        private static bool EnsureCallWndProcHookForThread(uint threadId)
        {
            if (threadId == 0 || Volatile.Read(ref _shuttingDown) != 0)
            {
                return false;
            }

            KeyValuePair<uint, IntPtr>? stale = null;
            bool installed = false;
            int installError = 0;
            lock (CallWndHooksLock)
            {
                IntPtr existing;
                if (CallWndHooks.TryGetValue(threadId, out existing))
                {
                    if (NativeWindowApi.IsThreadAlive(threadId))
                    {
                        return true;
                    }

                    CallWndHooks.Remove(threadId);
                    stale = new KeyValuePair<uint, IntPtr>(threadId, existing);
                }

                if (Volatile.Read(ref _shuttingDown) != 0)
                {
                    return false;
                }

                IntPtr hook = NativeWindowApi.SetWindowsHookExCallWndProc(
                    NativeWindowApi.WhCallWndProc,
                    SharedCallWndProc,
                    IntPtr.Zero,
                    threadId);
                if (hook == IntPtr.Zero)
                {
                    installError = Marshal.GetLastWin32Error();
                }
                else
                {
                    CallWndHooks[threadId] = hook;
                    installed = true;
                }
            }

            if (stale.HasValue)
            {
                bool removed = false;
                int removeError = 0;
                try
                {
                    removed = NativeWindowApi.UnhookWindowsHookEx(stale.Value.Value);
                    if (!removed)
                    {
                        removeError = Marshal.GetLastWin32Error();
                    }
                }
                catch
                {
                    removed = false;
                }

                EnqueueReport(
                    "control-callwnd-hook-removed",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "reason", "thread-exited",
                    "success", removed.ToString(),
                    "win32Error", removeError.ToString(CultureInfo.InvariantCulture));
            }

            if (installed)
            {
                EnqueueReport(
                    "control-callwnd-hook-installed",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "success", "True",
                    "win32Error", "0");
                return true;
            }

            if (installError != 0)
            {
                EnqueueReport(
                    "control-bridge-error",
                    "step", "install-callwndproc-hook",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "win32Error", installError.ToString(CultureInfo.InvariantCulture));
            }

            return false;
        }

        private static void RegisterTimingState(
            IntPtr hwnd,
            uint threadId,
            string className,
            string title)
        {
            if (!EnsureCallWndProcHookForThread(threadId))
            {
                return;
            }

            TimingStates[hwnd] = new TimingState
            {
                Hwnd = hwnd,
                ThreadId = threadId,
                ClassName = className ?? string.Empty,
                Title = title ?? string.Empty,
                IsChild = IsChildWindow(hwnd),
                MessageSequence = string.Empty
            };
        }

        private static IntPtr CallWndProcCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            Interlocked.Increment(ref _callbacksInFlight);
            try
            {
                if (nCode >= 0 && Volatile.Read(ref _shuttingDown) == 0)
                {
                    if (_insideCallWndProcCallback)
                    {
                        Interlocked.Increment(ref _reentrantCallbacks);
                    }
                    else
                    {
                        _insideCallWndProcCallback = true;
                        try
                        {
                            NativeWindowApi.CwpStruct cwp = (NativeWindowApi.CwpStruct)Marshal.PtrToStructure(
                                lParam,
                                typeof(NativeWindowApi.CwpStruct));
                            TimingState state;
                            if (TimingStates.TryGetValue(cwp.hwnd, out state)
                                && !state.Resolved
                                && state.MessagesObserved < TimingMaxMessages)
                            {
                                state.MessagesObserved++;
                                string label = MessageLabel(cwp.message);
                                if (state.FirstMessage == null)
                                {
                                    state.FirstMessage = label;
                                }

                                if (state.MessageSequence.Length < 512)
                                {
                                    state.MessageSequence = state.MessageSequence.Length == 0
                                        ? label
                                        : state.MessageSequence + "," + label;
                                }

                                try
                                {
                                    object control = WinFormsAccess.FromHandle(cwp.hwnd);
                                    if (control != null)
                                    {
                                        Type type = control.GetType();
                                        state.Resolved = true;
                                        state.FirstSuccessMessage = label;
                                        state.ControlType = type.FullName ?? type.Name;
                                        state.UserPaint = WinFormsAccess.ReadUserPaint(control);
                                    }
                                }
                                catch
                                {
                                    state.CallbackErrors++;
                                    Interlocked.Increment(ref _callbackErrors);
                                }
                            }
                        }
                        catch
                        {
                            Interlocked.Increment(ref _callbackErrors);
                        }
                        finally
                        {
                            _insideCallWndProcCallback = false;
                        }
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref _callbacksInFlight);
            }

            try
            {
                return NativeWindowApi.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
                return IntPtr.Zero;
            }
        }

        private static void CollectTimingStates(bool force)
        {
            foreach (KeyValuePair<IntPtr, TimingState> entry in TimingStates)
            {
                TimingState state = entry.Value;
                bool stillExists = NativeWindowApi.IsWindow(state.Hwnd);
                if (!force && !state.Completed && stillExists)
                {
                    continue;
                }

                TimingState removed;
                if (!TimingStates.TryRemove(entry.Key, out removed))
                {
                    continue;
                }

                EnqueueReport(
                    "fromhandle-timing-summary",
                    "hwnd", Hex(state.Hwnd),
                    "threadId", state.ThreadId.ToString(CultureInfo.InvariantCulture),
                    "class", state.ClassName,
                    "title", state.Title,
                    "isChild", state.IsChild.ToString(),
                    "messagesObserved", state.MessagesObserved.ToString(CultureInfo.InvariantCulture),
                    "messageSequence", state.MessageSequence ?? string.Empty,
                    "firstMessage", state.FirstMessage ?? "none",
                    "firstSuccessMessage", state.FirstSuccessMessage ?? "none",
                    "resolution", state.Resolved ? "control" : "unresolved",
                    "controlType", state.ControlType ?? string.Empty,
                    "userPaint", state.UserPaint ?? "unknown",
                    "windowStillExists", stillExists.ToString(),
                    "callbackErrors", state.CallbackErrors.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static bool EnsureMessageHookForThread(uint threadId)
        {
            if (threadId == 0 || Volatile.Read(ref _shuttingDown) != 0)
            {
                return false;
            }

            KeyValuePair<uint, IntPtr>? stale = null;
            bool installed = false;
            int installError = 0;
            lock (MessageHooksLock)
            {
                IntPtr existing;
                if (MessageHooks.TryGetValue(threadId, out existing))
                {
                    if (NativeWindowApi.IsThreadAlive(threadId))
                    {
                        return true;
                    }

                    MessageHooks.Remove(threadId);
                    stale = new KeyValuePair<uint, IntPtr>(threadId, existing);
                }

                if (Volatile.Read(ref _shuttingDown) != 0)
                {
                    return false;
                }

                IntPtr hook = NativeWindowApi.SetWindowsHookExGetMessage(
                    NativeWindowApi.WhGetMessage,
                    SharedGetMessageProc,
                    IntPtr.Zero,
                    threadId);
                if (hook == IntPtr.Zero)
                {
                    installError = Marshal.GetLastWin32Error();
                }
                else
                {
                    MessageHooks[threadId] = hook;
                    installed = true;
                }
            }

            if (stale.HasValue)
            {
                bool removed = false;
                int removeError = 0;
                try
                {
                    removed = NativeWindowApi.UnhookWindowsHookEx(stale.Value.Value);
                    if (!removed)
                    {
                        removeError = Marshal.GetLastWin32Error();
                    }
                }
                catch
                {
                    removed = false;
                }

                EnqueueReport(
                    "control-message-hook-removed",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "reason", "thread-exited",
                    "success", removed.ToString(),
                    "win32Error", removeError.ToString(CultureInfo.InvariantCulture));
            }

            if (installed)
            {
                EnqueueReport(
                    "control-message-hook-installed",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "success", "True",
                    "win32Error", "0");
                return true;
            }

            if (installError != 0)
            {
                EnqueueReport(
                    "control-bridge-error",
                    "step", "install-message-hook",
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "win32Error", installError.ToString(CultureInfo.InvariantCulture));
            }

            return false;
        }

        private static IntPtr GetMessageCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            Interlocked.Increment(ref _callbacksInFlight);
            try
            {
                if (nCode >= 0 && Volatile.Read(ref _shuttingDown) == 0)
                {
                    if (_insideGetMessageCallback)
                    {
                        Interlocked.Increment(ref _reentrantCallbacks);
                    }
                    else
                    {
                        _insideGetMessageCallback = true;
                        try
                        {
                            if (Marshal.ReadInt32(lParam, IntPtr.Size) == unchecked((int)_dispatchMessage))
                            {
                                ProcessPendingForCurrentThread();
                            }
                        }
                        catch
                        {
                            Interlocked.Increment(ref _callbackErrors);
                        }
                        finally
                        {
                            _insideGetMessageCallback = false;
                        }
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref _callbacksInFlight);
            }

            try
            {
                return NativeWindowApi.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
                return IntPtr.Zero;
            }
        }

        private static void ProcessPendingForCurrentThread()
        {
            uint currentThreadId = NativeMethods.GetCurrentThreadId();
            ConcurrentQueue<PendingClassification> queue = PendingByThread.GetOrAdd(
                currentThreadId,
                key => new ConcurrentQueue<PendingClassification>());
            PendingClassification task;
            if (queue.TryDequeue(out task))
            {
                try
                {
                    ProcessClassification(task);
                }
                catch
                {
                    Interlocked.Increment(ref _callbackErrors);
                }
                finally
                {
                    byte ignored;
                    PendingWindows.TryRemove(task.Hwnd, out ignored);
                }
            }
        }

        private static void ProcessClassification(PendingClassification task)
        {
            if (NativeMethods.GetCurrentThreadId() != task.ThreadId)
            {
                Interlocked.Increment(ref _callbackErrors);
                return;
            }

            bool exists = NativeWindowApi.IsWindow(task.Hwnd);
            string className = task.ClassName;
            if (exists)
            {
                StringBuilder classBuilder = new StringBuilder(256);
                if (NativeWindowApi.GetClassName(task.Hwnd, classBuilder, classBuilder.Capacity) > 0)
                {
                    className = classBuilder.ToString();
                }
            }

            bool isChild = exists && IsChildWindow(task.Hwnd);
            string classification;
            string controlType = string.Empty;
            string userPaint = "unknown";
            object control = null;
            if (exists)
            {
                try
                {
                    control = WinFormsAccess.FromHandle(task.Hwnd);
                }
                catch
                {
                    Interlocked.Increment(ref _callbackErrors);
                }

                if (control != null)
                {
                    Type type = control.GetType();
                    controlType = type.FullName ?? type.Name;
                    userPaint = WinFormsAccess.ReadUserPaint(control);
                    classification = "winforms-control";
                }
                else
                {
                    classification = IsWindowsFormsClass(className)
                        ? "unidentified"
                        : isChild ? "native-child" : "native-top-level";
                }
            }
            else
            {
                classification = "unidentified";
            }

            EnqueueReport(
                "window-classified",
                "hwnd", Hex(task.Hwnd),
                "threadId", task.ThreadId.ToString(CultureInfo.InvariantCulture),
                "ownerThreadId", NativeMethods.GetCurrentThreadId().ToString(CultureInfo.InvariantCulture),
                "class", className ?? string.Empty,
                "title", task.Title,
                "classification", classification,
                "controlType", controlType,
                "userPaint", userPaint,
                "isChild", isChild.ToString(),
                "windowExists", exists.ToString(),
                "basis", exists ? "owner-dispatch" : "window-gone");

            if (exists)
            {
                ClassifiedWindows[task.Hwnd] = 0;
            }

            if (exists
                && _mode == ControlBridgeMode.Deferred
                && IsWindowsFormsClass(className)
                && !ProbesByHwnd.ContainsKey(task.Hwnd))
            {
                TryInstallProbe(
                    task.Hwnd,
                    task.ThreadId,
                    className,
                    task.Title,
                    "owner-message",
                    true,
                    task.ObservedTick);
            }
        }

        private static bool TryInstallProbe(
            IntPtr hwnd,
            uint threadId,
            string className,
            string title,
            string reason,
            bool resolveAtInstall,
            int observedTick)
        {
            if (Volatile.Read(ref _shuttingDown) != 0 || hwnd == IntPtr.Zero)
            {
                return false;
            }

            if (NativeMethods.GetCurrentThreadId() != threadId)
            {
                Interlocked.Increment(ref _callbackErrors);
                return false;
            }

            uint ownerThreadId = NativeMethods.GetCurrentThreadId();
            ProbeState state = new ProbeState
            {
                Hwnd = hwnd,
                ThreadId = threadId,
                OwnerThreadId = ownerThreadId,
                ClassName = className ?? string.Empty,
                Title = title ?? string.Empty,
                Mode = ModeName(),
                InstallReason = reason,
                ProbeId = Interlocked.Increment(ref _nextProbeId),
                ObservedTick = observedTick > 0 ? observedTick : Environment.TickCount,
                InstallTick = Environment.TickCount,
                IsChild = IsChildWindow(hwnd),
                Resolution = "pending",
                UserPaint = "unknown"
            };

            if (!ProbesByHwnd.TryAdd(hwnd, state))
            {
                return false;
            }

            ProbesById[state.ProbeId] = state;
            state.InstallAttempted = true;
            int installError = 0;
            try
            {
                state.InstallSuccess = NativeWindowApi.SetWindowSubclass(
                    hwnd,
                    SharedSubclassProc,
                    SubclassId,
                    new UIntPtr((ulong)state.ProbeId));
                if (!state.InstallSuccess)
                {
                    installError = Marshal.GetLastWin32Error();
                }
            }
            catch
            {
                state.InstallSuccess = false;
                Interlocked.Increment(ref _callbackErrors);
            }
            state.InstallError = installError;

            if (!state.InstallSuccess)
            {
                ProbeState ignored;
                ProbesByHwnd.TryRemove(hwnd, out ignored);
                ProbesById.TryRemove(state.ProbeId, out ignored);
                EnqueueReport(
                    "control-probe-installed",
                    "hwnd", Hex(hwnd),
                    "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                    "ownerThreadId", state.OwnerThreadId.ToString(CultureInfo.InvariantCulture),
                    "class", state.ClassName,
                    "title", state.Title,
                    "mode", state.Mode,
                    "reason", reason,
                    "success", "False",
                    "win32Error", installError.ToString(CultureInfo.InvariantCulture));
                return false;
            }

            EnqueueReport(
                "control-probe-installed",
                "hwnd", Hex(hwnd),
                "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                "ownerThreadId", state.OwnerThreadId.ToString(CultureInfo.InvariantCulture),
                "class", state.ClassName,
                "title", state.Title,
                "mode", state.Mode,
                "reason", reason,
                "success", "True",
                "win32Error", "0");

            if (resolveAtInstall)
            {
                AttemptResolution(state, "install");
            }

            return true;
        }

        private static void AttemptResolution(ProbeState state, string phase)
        {
            if (state == null || state.Finalized || state.Resolution != "pending")
            {
                return;
            }

            if (state.DiscoveryAttempts >= MaxDiscoveryAttempts)
            {
                state.Resolution = "exhausted";
                return;
            }

            state.DiscoveryAttempts++;
            Interlocked.Increment(ref _discoveryAttempts);
            state.AttemptedMessages = string.IsNullOrEmpty(state.AttemptedMessages)
                ? phase
                : state.AttemptedMessages + "," + phase;
            object control = null;
            try
            {
                control = WinFormsAccess.FromHandle(state.Hwnd);
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
                state.CallbackErrors++;
            }

            if (control != null)
            {
                Type type = control.GetType();
                state.Resolution = "control";
                state.FirstResolution = phase;
                state.ControlType = type.FullName ?? type.Name;
                state.UserPaint = WinFormsAccess.ReadUserPaint(control);
            }
            else if (state.DiscoveryAttempts >= MaxDiscoveryAttempts)
            {
                state.Resolution = "exhausted";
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
            Interlocked.Increment(ref _callbacksInFlight);
            Interlocked.Increment(ref _subclassCallbackCount);
            try
            {
                if (_insideSubclassCallback)
                {
                    Interlocked.Increment(ref _reentrantCallbacks);
                }
                else
                {
                    _insideSubclassCallback = true;
                    try
                    {
                        ProbeState state;
                        long probeId = (long)refData.ToUInt64();
                        if (ProbesById.TryGetValue(probeId, out state) && state.Hwnd == hwnd)
                        {
                            Interlocked.Increment(ref _subclassMessageCount);
                            state.MessagesObserved++;
                            string label = MessageLabel(message);
                            state.LastMessage = label;

                            if (message == NativeWindowApi.WmNcDestroy)
                            {
                                if (!state.Completed)
                                {
                                    bool removed = false;
                                    try
                                    {
                                        removed = NativeWindowApi.RemoveWindowSubclass(
                                            hwnd,
                                            SharedSubclassProc,
                                            SubclassId);
                                    }
                                    catch
                                    {
                                        state.CallbackErrors++;
                                        Interlocked.Increment(ref _callbackErrors);
                                    }

                                    state.RemovedInNcDestroy = removed;
                                    state.Completed = true;
                                    ProbeState ignored;
                                    ProbesById.TryRemove(probeId, out ignored);
                                }
                            }
                            else if (state.Resolution == "pending" && !state.Finalized)
                            {
                                AttemptResolution(state, label);
                            }
                        }
                    }
                    catch
                    {
                        Interlocked.Increment(ref _callbackErrors);
                    }
                    finally
                    {
                        _insideSubclassCallback = false;
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref _callbacksInFlight);
            }

            try
            {
                return NativeWindowApi.DefSubclassProc(hwnd, message, wParam, lParam);
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
                return IntPtr.Zero;
            }
        }

        private static void EnqueueProbeSummary(ProbeState state, bool stillExists, bool retained)
        {
            state.Finalized = true;
            string discoveryResult;
            if (state.Resolution == "control")
            {
                discoveryResult = "control";
            }
            else if (state.Resolution == "exhausted")
            {
                discoveryResult = "exhausted";
            }
            else if (state.Completed)
            {
                discoveryResult = "unresolved";
            }
            else if (state.InstallSuccess && !stillExists)
            {
                discoveryResult = "subclass-lost";
            }
            else
            {
                discoveryResult = stillExists ? "pending" : "window-gone";
            }

            int delay = state.InstallTick >= state.ObservedTick
                ? state.InstallTick - state.ObservedTick
                : 0;
            EnqueueReport(
                "control-probe-summary",
                "hwnd", Hex(state.Hwnd),
                "threadId", state.ThreadId.ToString(CultureInfo.InvariantCulture),
                "ownerThreadId", state.OwnerThreadId.ToString(CultureInfo.InvariantCulture),
                "class", state.ClassName,
                "title", state.Title,
                "mode", state.Mode,
                "installReason", state.InstallReason,
                "installAttempted", state.InstallAttempted.ToString(),
                "installSuccess", state.InstallSuccess.ToString(),
                "installError", state.InstallError.ToString(CultureInfo.InvariantCulture),
                "observedToInstallMs", delay.ToString(CultureInfo.InvariantCulture),
                "messagesObserved", state.MessagesObserved.ToString(CultureInfo.InvariantCulture),
                "discoveryAttempts", state.DiscoveryAttempts.ToString(CultureInfo.InvariantCulture),
                "attemptedMessages", state.AttemptedMessages ?? string.Empty,
                "discoveryResult", discoveryResult,
                "firstResolution", state.FirstResolution ?? "none",
                "controlType", state.ControlType ?? string.Empty,
                "userPaint", state.UserPaint ?? "unknown",
                "isChild", state.IsChild.ToString(),
                "completedInSubclass", state.Completed.ToString(),
                "removedInNcDestroy", state.RemovedInNcDestroy.ToString(),
                "retainedForNcDestroy", retained.ToString(),
                "windowStillExists", stillExists.ToString(),
                "callbackErrors", state.CallbackErrors.ToString(CultureInfo.InvariantCulture));
        }

        private static void EnqueueReport(string eventName, params string[] pairs)
        {
            string[] allPairs = new string[pairs.Length + 2];
            allPairs[0] = "component";
            allPairs[1] = "control-bridge";
            Array.Copy(pairs, 0, allPairs, 2, pairs.Length);
            _reports.Enqueue(new ControlBridgeReport
            {
                EventName = eventName,
                Pairs = allPairs
            });
        }

        private static bool IsWindowsFormsClass(string className)
        {
            return !string.IsNullOrEmpty(className)
                && className.StartsWith("WindowsForms10.", StringComparison.Ordinal);
        }

        private static bool IsChildWindow(IntPtr hwnd)
        {
            IntPtr parent = NativeWindowApi.GetAncestor(hwnd, NativeWindowApi.GaParent);
            return parent != IntPtr.Zero && parent != NativeWindowApi.GetDesktopWindow();
        }

        private static string ModeName()
        {
            switch (_mode)
            {
                case ControlBridgeMode.AtCreation:
                    return "cbt";
                case ControlBridgeMode.Deferred:
                    return "late";
                case ControlBridgeMode.Timing:
                    return "timing";
                default:
                    return "off";
            }
        }

        private static string MessageLabel(uint message)
        {
            switch (message)
            {
                case 0x0001: return "WM_CREATE";
                case 0x0002: return "WM_DESTROY";
                case 0x0003: return "WM_MOVE";
                case 0x0005: return "WM_SIZE";
                case 0x0006: return "WM_ACTIVATE";
                case 0x000F: return "WM_PAINT";
                case 0x0014: return "WM_ERASEBKGND";
                case 0x0018: return "WM_SHOWWINDOW";
                case 0x0024: return "WM_GETMINMAXINFO";
                case 0x0030: return "WM_SETFONT";
                case 0x0081: return "WM_NCCREATE";
                case 0x0082: return "WM_NCDESTROY";
                default: return "0x" + message.ToString("X4", CultureInfo.InvariantCulture);
            }
        }

        private static string Hex(IntPtr handle)
        {
            return "0x" + handle.ToInt64().ToString("X", CultureInfo.InvariantCulture);
        }

        private sealed class PendingClassification
        {
            internal IntPtr Hwnd;
            internal uint ThreadId;
            internal string ClassName;
            internal string Title;
            internal int ObservedTick;
        }

        private sealed class TimingState
        {
            internal IntPtr Hwnd;
            internal uint ThreadId;
            internal string ClassName;
            internal string Title;
            internal bool IsChild;
            internal bool Resolved;
            internal int MessagesObserved;
            internal string FirstMessage;
            internal string FirstSuccessMessage;
            internal string MessageSequence;
            internal string ControlType;
            internal string UserPaint;
            internal long CallbackErrors;
            internal volatile bool Completed;
        }

        private sealed class ProbeState
        {
            internal IntPtr Hwnd;
            internal uint ThreadId;
            internal uint OwnerThreadId;
            internal string ClassName;
            internal string Title;
            internal string Mode;
            internal string InstallReason;
            internal long ProbeId;
            internal int ObservedTick;
            internal int InstallTick;
            internal bool InstallAttempted;
            internal bool InstallSuccess;
            internal int InstallError;
            internal bool IsChild;
            internal int MessagesObserved;
            internal string LastMessage;
            internal int DiscoveryAttempts;
            internal string AttemptedMessages;
            internal string Resolution;
            internal string FirstResolution;
            internal string ControlType;
            internal string UserPaint;
            internal long CallbackErrors;
            internal volatile bool Completed;
            internal volatile bool Finalized;
            internal bool RemovedInNcDestroy;
        }

        private static class WinFormsAccess
        {
            private static readonly MethodInfo GetStyleMethod = ResolveGetStyleMethod();

            internal static object FromHandle(IntPtr hwnd)
            {
                return System.Windows.Forms.Control.FromHandle(hwnd);
            }

            internal static string ReadUserPaint(object control)
            {
                if (GetStyleMethod == null)
                {
                    return "unknown";
                }

                try
                {
                    object value = GetStyleMethod.Invoke(
                        control,
                        new object[] { System.Windows.Forms.ControlStyles.UserPaint });
                    return value is bool && (bool)value ? "True" : "False";
                }
                catch
                {
                    return "unknown";
                }
            }

            private static MethodInfo ResolveGetStyleMethod()
            {
                try
                {
                    return typeof(System.Windows.Forms.Control).GetMethod(
                        "GetStyle",
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        null,
                        new Type[] { typeof(System.Windows.Forms.ControlStyles) },
                        null);
                }
                catch
                {
                    return null;
                }
            }
        }
    }
}
