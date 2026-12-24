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
        Timing,
        Visual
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
        private static readonly NativeWindowApi.SubclassProc SharedVisualSubclassProc =
            new NativeWindowApi.SubclassProc(VisualSubclassCallback);
        private static readonly object CallWndHooksLock = new object();
        private static readonly Dictionary<uint, IntPtr> CallWndHooks =
            new Dictionary<uint, IntPtr>();
        private static readonly UIntPtr SubclassId = new UIntPtr(0x49445333u);
        private static readonly UIntPtr VisualSubclassId = new UIntPtr(0x49445334u);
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
        private static readonly ConcurrentDictionary<IntPtr, VisualState> VisualStatesByHwnd =
            new ConcurrentDictionary<IntPtr, VisualState>();
        private static readonly ConcurrentDictionary<long, VisualState> VisualStatesById =
            new ConcurrentDictionary<long, VisualState>();

        private static ConcurrentQueue<ControlBridgeReport> _reports =
            new ConcurrentQueue<ControlBridgeReport>();
        private static ControlBridgeMode _mode;
        private static uint _dispatchMessage;
        private static long _nextProbeId;
        private static long _nextVisualId;
        private static string _visualTrigger;
        private static int _callbackErrors;
        private static int _reentrantCallbacks;
        private static int _callbacksInFlight;
        private static int _subclassCallbackCount;
        private static int _subclassMessageCount;
        private static int _discoveryAttempts;
        private static int _visualThemesApplied;
        private static int _visualControlsThemed;
        private static int _visualFirstPaintBeforeTheme;
        private static int _shuttingDown;

        [ThreadStatic]
        private static bool _insideSubclassCallback;

        [ThreadStatic]
        private static bool _insideGetMessageCallback;

        [ThreadStatic]
        private static bool _insideCallWndProcCallback;

        [ThreadStatic]
        private static bool _insideVisualSubclassCallback;

        [ThreadStatic]
        private static bool _insideVisualTheme;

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
            _nextVisualId = 0;
            _visualTrigger = "combined";
            _callbackErrors = 0;
            _reentrantCallbacks = 0;
            _callbacksInFlight = 0;
            _subclassCallbackCount = 0;
            _subclassMessageCount = 0;
            _discoveryAttempts = 0;
            _visualThemesApplied = 0;
            _visualControlsThemed = 0;
            _visualFirstPaintBeforeTheme = 0;
            _shuttingDown = 0;
            _reports = new ConcurrentQueue<ControlBridgeReport>();
            ProbesByHwnd.Clear();
            ProbesById.Clear();
            PendingByThread.Clear();
            PendingWindows.Clear();
            ClassifiedWindows.Clear();
            TimingStates.Clear();
            VisualStatesByHwnd.Clear();
            VisualStatesById.Clear();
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
            else if (configured.Equals("visual", StringComparison.OrdinalIgnoreCase))
            {
                _mode = ControlBridgeMode.Visual;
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
            if (_mode == ControlBridgeMode.Visual)
            {
                _visualTrigger = NormalizeVisualTrigger(
                    Environment.GetEnvironmentVariable("IISDARK_VISUAL_TRIGGER"));
                Environment.SetEnvironmentVariable("IISDARK_VISUAL_TRIGGER", null);
            }
            EnqueueReport(
                "control-bridge-started",
                "mode", ModeName(),
                "visualTrigger", _visualTrigger ?? string.Empty,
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

            if (_mode == ControlBridgeMode.Visual)
            {
                RegisterVisualState(hwnd, threadId, className, title);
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

            VisualState visual;
            if (VisualStatesByHwnd.TryGetValue(hwnd, out visual))
            {
                if (!string.IsNullOrEmpty(className))
                {
                    visual.ClassName = className;
                }

                if (!string.IsNullOrEmpty(title))
                {
                    visual.Title = title;
                }

                if (parent != IntPtr.Zero)
                {
                    visual.IsChild = parent != NativeWindowApi.GetDesktopWindow();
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

            if (_mode == ControlBridgeMode.Visual)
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
            CollectVisualStates(force);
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
                "visualStatesRemaining", VisualStatesByHwnd.Count.ToString(CultureInfo.InvariantCulture),
                "visualStatesRetained", VisualStatesById.Count.ToString(CultureInfo.InvariantCulture),
                "callbackErrors", Volatile.Read(ref _callbackErrors).ToString(CultureInfo.InvariantCulture),
                "reentrantCallbacks", Volatile.Read(ref _reentrantCallbacks).ToString(CultureInfo.InvariantCulture),
                "callbacksInFlight", Volatile.Read(ref _callbacksInFlight).ToString(CultureInfo.InvariantCulture),
                "subclassCallbackCount", Volatile.Read(ref _subclassCallbackCount).ToString(CultureInfo.InvariantCulture),
                "subclassMessageCount", Volatile.Read(ref _subclassMessageCount).ToString(CultureInfo.InvariantCulture),
                "discoveryAttempts", Volatile.Read(ref _discoveryAttempts).ToString(CultureInfo.InvariantCulture),
                "visualThemesApplied", Volatile.Read(ref _visualThemesApplied).ToString(CultureInfo.InvariantCulture),
                "visualControlsThemed", Volatile.Read(ref _visualControlsThemed).ToString(CultureInfo.InvariantCulture),
                "visualFirstPaintBeforeTheme", Volatile.Read(ref _visualFirstPaintBeforeTheme).ToString(CultureInfo.InvariantCulture));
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

                            if (_mode == ControlBridgeMode.Visual && !_insideVisualTheme)
                            {
                                ProcessVisualCallWnd(cwp);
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

        private static string NormalizeVisualTrigger(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "combined";
            }

            string normalized = value.Trim().ToLowerInvariant();
            if (normalized == "earliest"
                || normalized == "nccreate"
                || normalized == "create"
                || normalized == "showwindow"
                || normalized == "erasebkgnd"
                || normalized == "paint")
            {
                return normalized;
            }

            return "combined";
        }

        private static void RegisterVisualState(
            IntPtr hwnd,
            uint threadId,
            string className,
            string title)
        {
            if (!EnsureCallWndProcHookForThread(threadId))
            {
                return;
            }

            VisualState state = new VisualState
            {
                Hwnd = hwnd,
                ThreadId = threadId,
                ClassName = className ?? string.Empty,
                Title = title ?? string.Empty,
                VisualId = Interlocked.Increment(ref _nextVisualId),
                PendingSkipMessage = -1,
                MessageSequence = string.Empty
            };

            if (!VisualStatesByHwnd.TryAdd(hwnd, state))
            {
                return;
            }

            VisualStatesById[state.VisualId] = state;
        }

        private static void ProcessVisualCallWnd(NativeWindowApi.CwpStruct cwp)
        {
            VisualState state;
            if (!VisualStatesByHwnd.TryGetValue(cwp.hwnd, out state)
                || state.SubclassInstalled
                || state.SubclassAttempted
                || state.Finalized)
            {
                return;
            }

            RecordVisualMessage(state, cwp.message);
            if (!state.Resolved)
            {
                try
                {
                    object control = WinFormsAccess.FromHandle(cwp.hwnd);
                    if (control != null)
                    {
                        Type type = control.GetType();
                        state.Resolved = true;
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

            if (!state.Resolved)
            {
                return;
            }

            if (!TryInstallVisualSubclass(state, cwp.message))
            {
                return;
            }

            state.PendingSkipMessage = unchecked((int)cwp.message);
            ApplyVisualThemeForMessage(state, cwp.message);
        }

        private static bool TryInstallVisualSubclass(VisualState state, uint message)
        {
            state.SubclassAttempted = true;
            try
            {
                state.SubclassInstallSuccess = NativeWindowApi.SetWindowSubclass(
                    state.Hwnd,
                    SharedVisualSubclassProc,
                    VisualSubclassId,
                    new UIntPtr((ulong)state.VisualId));
                if (!state.SubclassInstallSuccess)
                {
                    state.SubclassInstallError = Marshal.GetLastWin32Error();
                }
            }
            catch
            {
                state.SubclassInstallSuccess = false;
                state.CallbackErrors++;
                Interlocked.Increment(ref _callbackErrors);
            }

            state.SubclassInstalled = state.SubclassInstallSuccess;
            EnqueueReport(
                "visual-subclass-installed",
                "hwnd", Hex(state.Hwnd),
                "threadId", state.ThreadId.ToString(CultureInfo.InvariantCulture),
                "threadMatch", (NativeMethods.GetCurrentThreadId() == state.ThreadId).ToString(),
                "class", state.ClassName,
                "title", state.Title,
                "controlType", state.ControlType ?? string.Empty,
                "userPaint", state.UserPaint ?? "unknown",
                "message", MessageLabel(message),
                "trigger", _visualTrigger,
                "success", state.SubclassInstallSuccess.ToString(),
                "win32Error", state.SubclassInstallError.ToString(CultureInfo.InvariantCulture));
            return state.SubclassInstalled;
        }

        private static void RecordVisualMessage(VisualState state, uint message)
        {
            state.MessagesObserved++;
            string label = MessageLabel(message);
            if (state.MessageSequence.Length < 700)
            {
                state.MessageSequence = state.MessageSequence.Length == 0
                    ? label
                    : state.MessageSequence + "," + label;
            }

            switch (message)
            {
                case NativeWindowApi.WmNcCreate:
                    state.SawNcCreate = true;
                    break;
                case NativeWindowApi.WmCreate:
                    state.SawCreate = true;
                    break;
                case NativeWindowApi.WmShowWindow:
                    state.SawShowWindow = true;
                    break;
                case NativeWindowApi.WmEraseBkgnd:
                    state.SawEraseBkgnd = true;
                    if (!state.FirstEraseSeen)
                    {
                        state.FirstEraseSeen = true;
                        state.FirstEraseBeforeTheme = !state.ThemeApplied;
                    }
                    break;
                case NativeWindowApi.WmPaint:
                    state.PaintCount++;
                    if (!state.FirstPaintSeen)
                    {
                        state.FirstPaintSeen = true;
                        state.FirstPaintMessage = label;
                        state.FirstPaintBeforeTheme = !state.ThemeApplied;
                        if (!state.ThemeApplied)
                        {
                            Interlocked.Increment(ref _visualFirstPaintBeforeTheme);
                        }
                    }
                    break;
            }
        }

        private static void ApplyVisualThemeForMessage(VisualState state, uint message)
        {
            if (state == null || state.Finalized || state.Completed || _insideVisualTheme)
            {
                return;
            }

            bool shouldApply = false;
            switch (_visualTrigger)
            {
                case "earliest":
                    shouldApply = !state.ThemeApplied;
                    break;
                case "nccreate":
                    shouldApply = !state.ThemeApplied && message == NativeWindowApi.WmNcCreate;
                    break;
                case "create":
                    shouldApply = !state.ThemeApplied && message == NativeWindowApi.WmCreate;
                    break;
                case "showwindow":
                    shouldApply = !state.ThemeApplied && message == NativeWindowApi.WmShowWindow;
                    break;
                case "erasebkgnd":
                    shouldApply = !state.ThemeApplied && message == NativeWindowApi.WmEraseBkgnd;
                    break;
                case "paint":
                    shouldApply = !state.ThemeApplied && message == NativeWindowApi.WmPaint;
                    break;
                default:
                    if (!state.ThemeApplied)
                    {
                        shouldApply = true;
                    }
                    else if (message == NativeWindowApi.WmShowWindow && !state.ReappliedShowWindow)
                    {
                        state.ReappliedShowWindow = true;
                        shouldApply = true;
                    }
                    else if (message == NativeWindowApi.WmEraseBkgnd && !state.ReappliedEraseBkgnd)
                    {
                        state.ReappliedEraseBkgnd = true;
                        shouldApply = true;
                    }
                    break;
            }

            if (!shouldApply)
            {
                return;
            }

            object control;
            try
            {
                control = WinFormsAccess.FromHandle(state.Hwnd);
            }
            catch
            {
                state.CallbackErrors++;
                Interlocked.Increment(ref _callbackErrors);
                return;
            }

            if (control == null)
            {
                return;
            }

            _insideVisualTheme = true;
            try
            {
                state.ThemeApplied = true;
                if (string.IsNullOrEmpty(state.ThemeFirstAppliedMessage))
                {
                    state.ThemeFirstAppliedMessage = MessageLabel(message);
                }
                state.ThemeAppliedMessage = MessageLabel(message);
                state.ThemeApplyCount++;
                Interlocked.Increment(ref _visualThemesApplied);
                int applied;
                int failures;
                VisualTheme.ApplyRecursive(control, state.Hwnd, out applied, out failures);
                state.ThemeControlsApplied += applied;
                state.ThemeTreeSize = applied;
                state.ThemeFailures += failures;
                Interlocked.Add(ref _visualControlsThemed, applied);
            }
            catch
            {
                state.ThemeFailures++;
                state.CallbackErrors++;
                Interlocked.Increment(ref _callbackErrors);
            }
            finally
            {
                _insideVisualTheme = false;
            }
        }

        private static IntPtr VisualSubclassCallback(
            IntPtr hwnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam,
            UIntPtr idSubclass,
            UIntPtr refData)
        {
            Interlocked.Increment(ref _callbacksInFlight);
            try
            {
                if (!_insideVisualSubclassCallback)
                {
                    _insideVisualSubclassCallback = true;
                    try
                    {
                        VisualState state;
                        long visualId = (long)refData.ToUInt64();
                        if (VisualStatesById.TryGetValue(visualId, out state)
                            && state.Hwnd == hwnd)
                        {
                            if (message == NativeWindowApi.WmNcDestroy)
                            {
                                if (!state.Completed)
                                {
                                    bool removed = false;
                                    try
                                    {
                                        removed = NativeWindowApi.RemoveWindowSubclass(
                                            hwnd,
                                            SharedVisualSubclassProc,
                                            VisualSubclassId);
                                    }
                                    catch
                                    {
                                        state.CallbackErrors++;
                                        Interlocked.Increment(ref _callbackErrors);
                                    }
                                    state.RemovedInNcDestroy = removed;
                                    state.Completed = true;
                                    VisualState ignored;
                                    VisualStatesById.TryRemove(visualId, out ignored);
                                }
                            }
                            else if (state.Finalized)
                            {
                                // O resumo já foi emitido no shutdown; só falta o WM_NCDESTROY.
                            }
                            else if (state.PendingSkipMessage == unchecked((int)message))
                            {
                                state.PendingSkipMessage = -1;
                            }
                            else
                            {
                                RecordVisualMessage(state, message);
                                ApplyVisualThemeForMessage(state, message);
                            }
                        }
                    }
                    catch
                    {
                        Interlocked.Increment(ref _callbackErrors);
                    }
                    finally
                    {
                        _insideVisualSubclassCallback = false;
                    }
                }
                else
                {
                    Interlocked.Increment(ref _reentrantCallbacks);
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

        private static void CollectVisualStates(bool force)
        {
            foreach (KeyValuePair<IntPtr, VisualState> entry in VisualStatesByHwnd)
            {
                VisualState state = entry.Value;
                bool stillExists = NativeWindowApi.IsWindow(state.Hwnd);
                if (!force && !state.Completed && stillExists)
                {
                    continue;
                }

                VisualState removed;
                if (!VisualStatesByHwnd.TryRemove(entry.Key, out removed))
                {
                    continue;
                }

                bool retained = force && stillExists && removed.SubclassInstalled && !removed.Completed;
                if (!retained)
                {
                    VisualState ignored;
                    VisualStatesById.TryRemove(removed.VisualId, out ignored);
                }

                EnqueueVisualSummary(removed, stillExists, retained);
            }
        }

        private static void EnqueueVisualSummary(VisualState state, bool stillExists, bool retained)
        {
            state.Finalized = true;
            EnqueueReport(
                "visual-summary",
                "hwnd", Hex(state.Hwnd),
                "threadId", state.ThreadId.ToString(CultureInfo.InvariantCulture),
                "trigger", _visualTrigger,
                "class", state.ClassName,
                "title", state.Title,
                "isChild", state.IsChild.ToString(),
                "controlType", state.ControlType ?? string.Empty,
                "userPaint", state.UserPaint ?? "unknown",
                "subclassAttempted", state.SubclassAttempted.ToString(),
                "subclassInstalled", state.SubclassInstalled.ToString(),
                "subclassInstallSuccess", state.SubclassInstallSuccess.ToString(),
                "subclassInstallError", state.SubclassInstallError.ToString(CultureInfo.InvariantCulture),
                "themeApplied", state.ThemeApplied.ToString(),
                "themeFirstAppliedMessage", state.ThemeFirstAppliedMessage ?? "none",
                "themeAppliedMessage", state.ThemeAppliedMessage ?? "none",
                "themeApplyCount", state.ThemeApplyCount.ToString(CultureInfo.InvariantCulture),
                "themeControlsApplied", state.ThemeControlsApplied.ToString(CultureInfo.InvariantCulture),
                "themeTreeSize", state.ThemeTreeSize.ToString(CultureInfo.InvariantCulture),
                "themeFailures", state.ThemeFailures.ToString(CultureInfo.InvariantCulture),
                "sawNcCreate", state.SawNcCreate.ToString(),
                "sawCreate", state.SawCreate.ToString(),
                "sawShowWindow", state.SawShowWindow.ToString(),
                "sawEraseBkgnd", state.SawEraseBkgnd.ToString(),
                "paintCount", state.PaintCount.ToString(CultureInfo.InvariantCulture),
                "firstPaintMessage", state.FirstPaintMessage ?? "none",
                "firstPaintBeforeTheme", state.FirstPaintBeforeTheme.ToString(),
                "firstEraseBeforeTheme", state.FirstEraseBeforeTheme.ToString(),
                "messagesObserved", state.MessagesObserved.ToString(CultureInfo.InvariantCulture),
                "messageSequence", state.MessageSequence ?? string.Empty,
                "completed", state.Completed.ToString(),
                "removedInNcDestroy", state.RemovedInNcDestroy.ToString(),
                "windowStillExists", stillExists.ToString(),
                "retainedForNcDestroy", retained.ToString(),
                "callbackErrors", state.CallbackErrors.ToString(CultureInfo.InvariantCulture));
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
                case ControlBridgeMode.Visual:
                    return "visual";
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

        private sealed class VisualState
        {
            internal IntPtr Hwnd;
            internal uint ThreadId;
            internal string ClassName;
            internal string Title;
            internal bool IsChild;
            internal long VisualId;
            internal int PendingSkipMessage;
            internal string MessageSequence;
            internal int MessagesObserved;
            internal bool Resolved;
            internal string ControlType;
            internal string UserPaint;
            internal bool SubclassAttempted;
            internal bool SubclassInstalled;
            internal bool SubclassInstallSuccess;
            internal int SubclassInstallError;
            internal bool ThemeApplied;
            internal string ThemeFirstAppliedMessage;
            internal string ThemeAppliedMessage;
            internal int ThemeApplyCount;
            internal int ThemeControlsApplied;
            internal int ThemeTreeSize;
            internal int ThemeFailures;
            internal bool ReappliedShowWindow;
            internal bool ReappliedEraseBkgnd;
            internal bool SawNcCreate;
            internal bool SawCreate;
            internal bool SawShowWindow;
            internal bool SawEraseBkgnd;
            internal int PaintCount;
            internal bool FirstEraseSeen;
            internal bool FirstEraseBeforeTheme;
            internal bool FirstPaintSeen;
            internal string FirstPaintMessage;
            internal bool FirstPaintBeforeTheme;
            internal long CallbackErrors;
            internal bool RemovedInNcDestroy;
            internal volatile bool Completed;
            internal volatile bool Finalized;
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

        private static class VisualTheme
        {
            internal static void ApplyRecursive(
                object root,
                IntPtr hwnd,
                out int applied,
                out int failures)
            {
                applied = 0;
                failures = 0;
                System.Windows.Forms.Control rootControl = root as System.Windows.Forms.Control;
                if (rootControl == null)
                {
                    return;
                }

                System.Drawing.Color background = System.Drawing.Color.FromArgb(30, 30, 30);
                System.Drawing.Color surface = System.Drawing.Color.FromArgb(45, 45, 48);
                System.Drawing.Color foreground = System.Drawing.Color.FromArgb(238, 238, 238);
                Queue<System.Windows.Forms.Control> queue =
                    new Queue<System.Windows.Forms.Control>();
                HashSet<System.Windows.Forms.Control> seen =
                    new HashSet<System.Windows.Forms.Control>();
                queue.Enqueue(rootControl);

                while (queue.Count > 0 && applied < 2048)
                {
                    System.Windows.Forms.Control control = queue.Dequeue();
                    if (!seen.Add(control))
                    {
                        continue;
                    }

                    try
                    {
                        ApplyOne(control, background, surface, foreground);
                        applied++;
                    }
                    catch
                    {
                        failures++;
                    }

                    try
                    {
                        foreach (System.Windows.Forms.Control child in control.Controls)
                        {
                            queue.Enqueue(child);
                        }
                    }
                    catch
                    {
                        failures++;
                    }
                }

                try
                {
                    IisDarkToolStripTheme.ApplyGlobal();
                    IisVisualColors.TryPatchFrom(rootControl);
                }
                catch
                {
                    failures++;
                }
            }

            private static void ApplyOne(
                System.Windows.Forms.Control control,
                System.Drawing.Color background,
                System.Drawing.Color surface,
                System.Drawing.Color foreground)
            {
                if (control is System.Windows.Forms.Form && ((System.Windows.Forms.Form)control).TopLevel)
                {
                    TrySetDarkTitleBar(control.Handle);
                }

                if (control is System.Windows.Forms.ComboBox
                    && ((System.Windows.Forms.ComboBox)control).FlatStyle
                        != System.Windows.Forms.FlatStyle.Flat)
                {
                    // ComboBox DropDownList só respeita BackColor com estilo flat.
                    ((System.Windows.Forms.ComboBox)control).FlatStyle =
                        System.Windows.Forms.FlatStyle.Flat;
                }

                bool useSurface = control is System.Windows.Forms.ButtonBase
                    || control is System.Windows.Forms.TextBoxBase
                    || control is System.Windows.Forms.ListBox
                    || control is System.Windows.Forms.ListView
                    || control is System.Windows.Forms.TreeView
                    || control is System.Windows.Forms.ComboBox
                    || control is System.Windows.Forms.PropertyGrid
                    || control is System.Windows.Forms.DataGridView
                    || control is System.Windows.Forms.ToolStrip;
                System.Drawing.Color target = useSurface ? surface : background;
                if (control.BackColor != target)
                {
                    control.BackColor = target;
                }

                if (control.ForeColor != foreground)
                {
                    control.ForeColor = foreground;
                }

                if (control is System.Windows.Forms.ToolStrip)
                {
                    IisDarkToolStripTheme.Apply(
                        (System.Windows.Forms.ToolStrip)control,
                        foreground);
                }

                if (control is System.Windows.Forms.ListView)
                {
                    IisNativeListViewTheme.ApplyHeader(
                        (System.Windows.Forms.ListView)control);
                }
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
        }
    }
}
