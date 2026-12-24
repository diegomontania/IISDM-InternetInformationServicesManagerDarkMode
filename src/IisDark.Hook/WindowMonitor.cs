using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using IisDark.Diagnostics;
using CbtProc = IisDark.Hook.NativeWindowApi.CbtProc;
using WinEventProc = IisDark.Hook.NativeWindowApi.WinEventProc;

namespace IisDark.Hook
{
    public static class HookRuntime
    {
        public static bool WaitUntilReady(int timeoutMilliseconds = 5000)
        {
            try
            {
                return WindowMonitor.WaitUntilReady(timeoutMilliseconds);
            }
            catch
            {
                return false;
            }
        }

        public static bool Shutdown(int timeoutMilliseconds = 5000)
        {
            try
            {
                return WindowMonitor.Shutdown(timeoutMilliseconds);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsWindowMonitorRunning
        {
            get { return WindowMonitor.IsRunning; }
        }
    }

    internal enum WindowEventKind
    {
        Create,
        Destroy,
        Observe,
        EnumerateRequest
    }

    internal enum WindowEventSource
    {
        Cbt,
        WinEvent,
        Enumeration
    }

    internal struct RawWindowEvent
    {
        internal WindowEventKind Kind;
        internal WindowEventSource Source;
        internal IntPtr Hwnd;
        internal uint ThreadId;
    }

    internal static class WindowMonitor
    {
        private const int QueueCapacity = 8192;

        private static readonly object StateLock = new object();
        private static readonly object HooksLock = new object();
        private static readonly Dictionary<uint, ThreadHookRegistration> ThreadHooks =
            new Dictionary<uint, ThreadHookRegistration>();
        private static readonly Dictionary<IntPtr, WindowSnapshot> WindowCache =
            new Dictionary<IntPtr, WindowSnapshot>();

        private static int _started;
        private static int _shutdownStarted;
        private static int _shutdownRequested;
        private static uint _processId;
        private static string _runId;
        private static Thread _monitorThread;
        private static Thread _workerThread;
        private static uint _monitorThreadId;
        private static IntPtr _winEventHook;
        private static WinEventProc _winEventProc;
        private static readonly CbtProc SharedCbtProc = new CbtProc(CbtCallback);
        private static ManualResetEvent _monitorReady;
        private static ManualResetEvent _monitorStopped;
        private static ManualResetEvent _workerStopped;
        private static AutoResetEvent _hasEvents;
        private static ConcurrentQueue<RawWindowEvent> _queue;
        private static int _queueCount;
        private static long _enqueuedCount;
        private static long _processedCount;
        private static long _droppedQueueFull;
        private static long _droppedAfterShutdown;
        private static long _callbackErrors;
        private static long _reentrantCallbacks;

        [ThreadStatic]
        private static bool _insideCbtCallback;

        internal static bool IsRunning
        {
            get
            {
                return Volatile.Read(ref _started) != 0
                    && Volatile.Read(ref _shutdownRequested) == 0;
            }
        }

        internal static bool Start()
        {
            lock (StateLock)
            {
                if (Volatile.Read(ref _started) != 0)
                {
                    return IsRunning;
                }

                if (Volatile.Read(ref _shutdownStarted) != 0)
                {
                    return false;
                }

                _processId = NativeMethods.GetCurrentProcessId();
                _runId = Environment.GetEnvironmentVariable(HookContract.RunIdEnvironmentVariable) ?? "none";
                _queue = new ConcurrentQueue<RawWindowEvent>();
                _queueCount = 0;
                Interlocked.Exchange(ref _enqueuedCount, 0);
                Interlocked.Exchange(ref _processedCount, 0);
                Interlocked.Exchange(ref _droppedQueueFull, 0);
                Interlocked.Exchange(ref _droppedAfterShutdown, 0);
                Interlocked.Exchange(ref _callbackErrors, 0);
                Interlocked.Exchange(ref _reentrantCallbacks, 0);
                _hasEvents = new AutoResetEvent(false);
                _monitorReady = new ManualResetEvent(false);
                _monitorStopped = new ManualResetEvent(false);
                _workerStopped = new ManualResetEvent(false);
                _monitorThreadId = 0;
                _winEventHook = IntPtr.Zero;
                _winEventProc = null;
                lock (HooksLock)
                {
                    ThreadHooks.Clear();
                }

                WindowCache.Clear();
                _workerThread = new Thread(WorkerThreadProc)
                {
                    IsBackground = true,
                    Name = "IisDark.WindowWorker"
                };
                _monitorThread = new Thread(MonitorThreadProc)
                {
                    IsBackground = true,
                    Name = "IisDark.WindowEventMonitor"
                };
                Interlocked.Exchange(ref _started, 1);
                try
                {
                    AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
                }
                catch
                {
                    // O encerramento explícito continua disponível via HookRuntime.Shutdown.
                }

                _workerThread.Start();
                _monitorThread.Start();
            }

            LogEvent(
                "window-monitor-started",
                Fields(
                    "pid", _processId.ToString(CultureInfo.InvariantCulture),
                    "queueCapacity", QueueCapacity.ToString(CultureInfo.InvariantCulture),
                    "winEventOutOfContext", "True"));

            try
            {
                InstallCbtHookForThread(NativeMethods.GetCurrentThreadId(), "current-thread");
            }
            catch (Exception exception)
            {
                LogError("install-current-thread", exception);
            }

            Enqueue(new RawWindowEvent
            {
                Kind = WindowEventKind.EnumerateRequest,
                Source = WindowEventSource.Enumeration
            });
            return true;
        }

        internal static bool WaitUntilReady(int timeoutMilliseconds)
        {
            if (timeoutMilliseconds < 0)
            {
                timeoutMilliseconds = 0;
            }

            ManualResetEvent ready = _monitorReady;
            return ready != null && ready.WaitOne(timeoutMilliseconds);
        }

        internal static bool Shutdown(int timeoutMilliseconds)
        {
            if (timeoutMilliseconds < 0)
            {
                timeoutMilliseconds = 0;
            }

            if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0)
            {
                ManualResetEvent existingWorker = _workerStopped;
                return existingWorker != null && existingWorker.WaitOne(timeoutMilliseconds);
            }

            if (Volatile.Read(ref _started) == 0)
            {
                return true;
            }

            bool success = true;
            try
            {
                ManualResetEvent ready = _monitorReady;
                if (ready != null && !ready.WaitOne(timeoutMilliseconds))
                {
                    success = false;
                }

                uint nativeThreadId = _monitorThreadId;
                if (nativeThreadId != 0)
                {
                    NativeWindowApi.PostThreadMessage(
                        nativeThreadId,
                        NativeWindowApi.WmQuit,
                        IntPtr.Zero,
                        IntPtr.Zero);
                }
                else
                {
                    success = false;
                }

                ManualResetEvent monitorStopped = _monitorStopped;
                if (monitorStopped == null || !monitorStopped.WaitOne(timeoutMilliseconds))
                {
                    success = false;
                }

                Interlocked.Exchange(ref _shutdownRequested, 1);
                AutoResetEvent signal = _hasEvents;
                if (signal != null)
                {
                    signal.Set();
                }

                ManualResetEvent workerStopped = _workerStopped;
                if (workerStopped == null || !workerStopped.WaitOne(timeoutMilliseconds))
                {
                    success = false;
                }
            }
            catch (Exception exception)
            {
                LogError("shutdown", exception);
                success = false;
            }

            return success;
        }

        private static void OnProcessExit(object sender, EventArgs e)
        {
            try
            {
                Shutdown(1500);
            }
            catch
            {
                // O processo está encerrando; nenhuma exceção deve atravessar este evento.
            }
        }

        private static void MonitorThreadProc()
        {
            try
            {
                _monitorThreadId = NativeMethods.GetCurrentThreadId();
                NativeWindowApi.Msg message;
                NativeWindowApi.PeekMessage(
                    out message,
                    IntPtr.Zero,
                    0,
                    0,
                    NativeWindowApi.PmNoRemove);

                _winEventProc = new WinEventProc(WinEventCallback);
                IntPtr hook = NativeWindowApi.SetWinEventHook(
                    NativeWindowApi.EventObjectCreate,
                    NativeWindowApi.EventObjectDestroy,
                    IntPtr.Zero,
                    _winEventProc,
                    _processId,
                    0,
                    NativeWindowApi.WineventOutOfContext);
                int installError = hook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
                _winEventHook = hook;
                LogEvent(
                    "winevent-hook-installed",
                    Fields(
                        "pid", _processId.ToString(CultureInfo.InvariantCulture),
                        "eventMin", "0x8000",
                        "eventMax", "0x8001",
                        "outOfContext", "True",
                        "success", (hook != IntPtr.Zero).ToString(),
                        "win32Error", installError.ToString(CultureInfo.InvariantCulture),
                        "hook", Hex(hook)));

                _monitorReady.Set();

                while (true)
                {
                    int result = NativeWindowApi.GetMessage(out message, IntPtr.Zero, 0, 0);
                    if (result == -1)
                    {
                        LogErrorText(
                            "message-loop",
                            "GetMessage falhou: " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture));
                        break;
                    }

                    if (result == 0)
                    {
                        break;
                    }

                    NativeWindowApi.TranslateMessage(ref message);
                    NativeWindowApi.DispatchMessage(ref message);
                }
            }
            catch (Exception exception)
            {
                LogError("window-event-monitor", exception);
            }
            finally
            {
                ManualResetEvent ready = _monitorReady;
                if (ready != null)
                {
                    ready.Set();
                }

                IntPtr hook = _winEventHook;
                if (hook != IntPtr.Zero)
                {
                    bool removed = NativeWindowApi.UnhookWinEvent(hook);
                    int removeError = removed ? 0 : Marshal.GetLastWin32Error();
                    _winEventHook = IntPtr.Zero;
                    LogEvent(
                        "winevent-hook-removed",
                        Fields(
                            "pid", _processId.ToString(CultureInfo.InvariantCulture),
                            "success", removed.ToString(),
                            "win32Error", removeError.ToString(CultureInfo.InvariantCulture),
                            "hook", Hex(hook)));
                }

                ManualResetEvent stopped = _monitorStopped;
                if (stopped != null)
                {
                    stopped.Set();
                }
            }
        }

        private static void WorkerThreadProc()
        {
            try
            {
                while (true)
                {
                    AutoResetEvent signal = _hasEvents;
                    if (signal != null)
                    {
                        signal.WaitOne(50);
                    }

                    DrainQueue();
                    if (Volatile.Read(ref _shutdownRequested) != 0
                        && Volatile.Read(ref _queueCount) == 0)
                    {
                        break;
                    }
                }
            }
            catch (Exception exception)
            {
                LogError("window-worker", exception);
            }
            finally
            {
                try
                {
                    UninstallAllCbtHooks("shutdown");
                }
                catch (Exception exception)
                {
                    LogError("uninstall-thread-hooks", exception);
                }

                try
                {
                    DrainQueue();
                }
                catch (Exception exception)
                {
                    LogError("drain-queue", exception);
                }

                LogMonitorStopped();
                ManualResetEvent stopped = _workerStopped;
                if (stopped != null)
                {
                    stopped.Set();
                }
            }
        }

        private static void DrainQueue()
        {
            ConcurrentQueue<RawWindowEvent> queue = _queue;
            if (queue == null)
            {
                return;
            }

            RawWindowEvent raw;
            while (queue.TryDequeue(out raw))
            {
                Interlocked.Decrement(ref _queueCount);
                Interlocked.Increment(ref _processedCount);
                try
                {
                    ProcessRawEvent(raw);
                }
                catch (Exception exception)
                {
                    LogError("process-window-event", exception);
                }
            }
        }

        private static void ProcessRawEvent(RawWindowEvent raw)
        {
            if (raw.Kind == WindowEventKind.EnumerateRequest)
            {
                EnumerateExistingWindows();
                return;
            }

            if (raw.Hwnd == IntPtr.Zero)
            {
                return;
            }

            HandleWindowEvent(raw);
        }

        private static void EnumerateExistingWindows()
        {
            try
            {
                List<IntPtr> topLevelWindows = new List<IntPtr>();
                NativeWindowApi.EnumWindowsProc topLevelCallback = delegate(IntPtr hwnd, IntPtr lParam)
                {
                    topLevelWindows.Add(hwnd);
                    return true;
                };
                NativeWindowApi.EnumWindows(topLevelCallback, IntPtr.Zero);

                List<IntPtr> processWindows = new List<IntPtr>();
                foreach (IntPtr topLevel in topLevelWindows)
                {
                    uint processId;
                    uint threadId = NativeWindowApi.GetWindowThreadProcessId(topLevel, out processId);
                    if (threadId == 0 || processId != _processId)
                    {
                        continue;
                    }

                    processWindows.Add(topLevel);
                    NativeWindowApi.EnumWindowsProc childCallback = delegate(IntPtr hwnd, IntPtr lParam)
                    {
                        processWindows.Add(hwnd);
                        return true;
                    };
                    NativeWindowApi.EnumChildWindows(topLevel, childCallback, IntPtr.Zero);
                }

                foreach (IntPtr hwnd in processWindows)
                {
                    HandleWindowEvent(new RawWindowEvent
                    {
                        Kind = WindowEventKind.Observe,
                        Source = WindowEventSource.Enumeration,
                        Hwnd = hwnd
                    });
                }
            }
            catch (Exception exception)
            {
                LogError("enumerate-existing-windows", exception);
            }
        }

        private static void HandleWindowEvent(RawWindowEvent raw)
        {
            WindowSnapshot snapshot;
            string captureError;
            bool live = WindowInspector.TryCapture(raw.Hwnd, out snapshot, out captureError);
            WindowSnapshot cached;
            bool fromCache = false;
            WindowSnapshot metadata = null;

            if (live)
            {
                WindowCache[raw.Hwnd] = snapshot;
                metadata = snapshot;
            }
            else if (WindowCache.TryGetValue(raw.Hwnd, out cached))
            {
                metadata = cached;
                fromCache = true;
            }

            uint threadId = metadata != null ? metadata.ThreadId : raw.ThreadId;
            uint processId = metadata != null ? metadata.ProcessId : _processId;
            if (metadata == null)
            {
                uint queriedProcessId;
                uint queriedThreadId = NativeWindowApi.GetWindowThreadProcessId(
                    raw.Hwnd,
                    out queriedProcessId);
                if (queriedThreadId != 0)
                {
                    threadId = queriedThreadId;
                    processId = queriedProcessId;
                }
            }

            if (metadata != null && processId != _processId)
            {
                return;
            }

            if ((raw.Kind == WindowEventKind.Create || raw.Kind == WindowEventKind.Observe)
                && threadId != 0)
            {
                InstallCbtHookForThread(threadId, "window-discovered");
            }

            string eventName;
            if (raw.Kind == WindowEventKind.Create)
            {
                eventName = "window-created";
            }
            else if (raw.Kind == WindowEventKind.Destroy)
            {
                eventName = "window-destroyed";
            }
            else
            {
                eventName = "window-observed";
            }

            string source = raw.Source == WindowEventSource.Cbt
                ? "cbt"
                : raw.Source == WindowEventSource.WinEvent ? "winevent" : "enumeration";
            Dictionary<string, string> fields = Fields(
                "source", source,
                "hwnd", Hex(raw.Hwnd),
                "pid", processId.ToString(CultureInfo.InvariantCulture),
                "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                "class", metadata == null ? string.Empty : metadata.ClassName,
                "title", metadata == null ? string.Empty : metadata.Title,
                "parent", metadata == null ? string.Empty : Hex(metadata.Parent),
                "owner", metadata == null ? string.Empty : Hex(metadata.Owner),
                "metadataSource", live ? "live" : fromCache ? "cache" : "unavailable",
                "metadataAvailable", (metadata != null).ToString(),
                "titleRetrieved", metadata == null ? "False" : metadata.TitleRetrieved.ToString());

            if (raw.Source == WindowEventSource.Cbt && raw.ThreadId != 0)
            {
                fields["callbackThreadId"] = raw.ThreadId.ToString(CultureInfo.InvariantCulture);
            }
            else if (raw.Source == WindowEventSource.WinEvent)
            {
                fields["eventThreadId"] = raw.ThreadId.ToString(CultureInfo.InvariantCulture);
            }

            if (metadata == null && !string.IsNullOrEmpty(captureError))
            {
                fields["captureError"] = captureError;
            }

            LogEvent(eventName, fields);
        }

        private static bool InstallCbtHookForThread(uint threadId, string reason)
        {
            if (threadId == 0 || Volatile.Read(ref _shutdownStarted) != 0)
            {
                return false;
            }

            bool attempted = false;
            bool success = false;
            int installError = 0;
            try
            {
                lock (HooksLock)
                {
                    if (ThreadHooks.ContainsKey(threadId))
                    {
                        return true;
                    }

                    if (Volatile.Read(ref _shutdownStarted) != 0)
                    {
                        return false;
                    }

                    attempted = true;
                    CbtProc procedure = SharedCbtProc;
                    IntPtr hook = NativeWindowApi.SetWindowsHookEx(
                        NativeWindowApi.WhCbt,
                        procedure,
                        IntPtr.Zero,
                        threadId);
                    if (hook == IntPtr.Zero)
                    {
                        installError = Marshal.GetLastWin32Error();
                    }
                    else
                    {
                        ThreadHooks[threadId] = new ThreadHookRegistration
                        {
                            ThreadId = threadId,
                            Handle = hook,
                            Procedure = procedure
                        };
                        success = true;
                    }
                }
            }
            catch (Exception exception)
            {
                LogError("set-windows-hook-ex", exception);
            }

            if (attempted)
            {
                LogEvent(
                    "thread-hook-installed",
                    Fields(
                        "pid", _processId.ToString(CultureInfo.InvariantCulture),
                        "threadId", threadId.ToString(CultureInfo.InvariantCulture),
                        "reason", reason,
                        "success", success.ToString(),
                        "win32Error", installError.ToString(CultureInfo.InvariantCulture)));
            }

            return success;
        }

        private static void UninstallAllCbtHooks(string reason)
        {
            List<ThreadHookRegistration> registrations = new List<ThreadHookRegistration>();
            lock (HooksLock)
            {
                registrations.AddRange(ThreadHooks.Values);
                ThreadHooks.Clear();
            }

            foreach (ThreadHookRegistration registration in registrations)
            {
                bool removed;
                int removeError = 0;
                try
                {
                    removed = NativeWindowApi.UnhookWindowsHookEx(registration.Handle);
                    if (!removed)
                    {
                        removeError = Marshal.GetLastWin32Error();
                    }
                }
                catch (Exception exception)
                {
                    removed = false;
                    LogError("unhook-windows-hook-ex", exception);
                }

                LogEvent(
                    "thread-hook-removed",
                    Fields(
                        "pid", _processId.ToString(CultureInfo.InvariantCulture),
                        "threadId", registration.ThreadId.ToString(CultureInfo.InvariantCulture),
                        "reason", reason,
                        "success", removed.ToString(),
                        "win32Error", removeError.ToString(CultureInfo.InvariantCulture)));
            }
        }

        private static void LogMonitorStopped()
        {
            LogEvent(
                "window-monitor-stopped",
                Fields(
                    "pid", _processId.ToString(CultureInfo.InvariantCulture),
                    "queued", Interlocked.Read(ref _enqueuedCount).ToString(CultureInfo.InvariantCulture),
                    "processed", Interlocked.Read(ref _processedCount).ToString(CultureInfo.InvariantCulture),
                    "droppedQueueFull", Interlocked.Read(ref _droppedQueueFull).ToString(CultureInfo.InvariantCulture),
                    "droppedAfterShutdown", Interlocked.Read(ref _droppedAfterShutdown).ToString(CultureInfo.InvariantCulture),
                    "callbackErrors", Interlocked.Read(ref _callbackErrors).ToString(CultureInfo.InvariantCulture),
                    "reentrantCallbacks", Interlocked.Read(ref _reentrantCallbacks).ToString(CultureInfo.InvariantCulture),
                    "remainingQueue", Volatile.Read(ref _queueCount).ToString(CultureInfo.InvariantCulture)));
        }

        private static void Enqueue(RawWindowEvent raw)
        {
            ConcurrentQueue<RawWindowEvent> queue = _queue;
            AutoResetEvent signal = _hasEvents;
            if (queue == null || signal == null)
            {
                return;
            }

            if (Volatile.Read(ref _shutdownRequested) != 0)
            {
                Interlocked.Increment(ref _droppedAfterShutdown);
                return;
            }

            int count = Interlocked.Increment(ref _queueCount);
            if (count > QueueCapacity)
            {
                Interlocked.Decrement(ref _queueCount);
                Interlocked.Increment(ref _droppedQueueFull);
                return;
            }

            queue.Enqueue(raw);
            Interlocked.Increment(ref _enqueuedCount);
            try
            {
                signal.Set();
            }
            catch
            {
                // O sinal é apenas uma otimização; o worker também acorda por timeout.
            }
        }

        private static IntPtr CbtCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode == NativeWindowApi.HcbtCreateWnd
                    || nCode == NativeWindowApi.HcbtDestroyWnd)
                {
                    if (_insideCbtCallback)
                    {
                        Interlocked.Increment(ref _reentrantCallbacks);
                    }
                    else
                    {
                        _insideCbtCallback = true;
                        try
                        {
                            Enqueue(new RawWindowEvent
                            {
                                Kind = nCode == NativeWindowApi.HcbtCreateWnd
                                    ? WindowEventKind.Create
                                    : WindowEventKind.Destroy,
                                Source = WindowEventSource.Cbt,
                                Hwnd = wParam
                            });
                        }
                        catch
                        {
                            Interlocked.Increment(ref _callbackErrors);
                        }
                        finally
                        {
                            _insideCbtCallback = false;
                        }
                    }
                }
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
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

        private static void WinEventCallback(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint idEventThread,
            uint dwmsEventTime)
        {
            try
            {
                if (hwnd == IntPtr.Zero
                    || idObject != NativeWindowApi.ObjidWindow
                    || idChild != NativeWindowApi.ChildIdSelf)
                {
                    return;
                }

                if (eventType != NativeWindowApi.EventObjectCreate
                    && eventType != NativeWindowApi.EventObjectDestroy)
                {
                    return;
                }

                Enqueue(new RawWindowEvent
                {
                    Kind = eventType == NativeWindowApi.EventObjectCreate
                        ? WindowEventKind.Create
                        : WindowEventKind.Destroy,
                    Source = WindowEventSource.WinEvent,
                    Hwnd = hwnd,
                    ThreadId = idEventThread
                });
            }
            catch
            {
                Interlocked.Increment(ref _callbackErrors);
            }
        }

        private static Dictionary<string, string> Fields(params string[] pairs)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int index = 0; index + 1 < pairs.Length; index += 2)
            {
                fields[pairs[index]] = pairs[index + 1] ?? string.Empty;
            }

            return fields;
        }

        private static void LogEvent(string eventName, Dictionary<string, string> fields)
        {
            try
            {
                if (!fields.ContainsKey("runId"))
                {
                    fields["runId"] = _runId ?? "none";
                }

                if (!fields.ContainsKey("component"))
                {
                    fields["component"] = "window-monitor";
                }

                DiagnosticLog.TryWrite("hook", eventName, fields);
            }
            catch
            {
                // Diagnóstico nunca deve escapar para os hooks.
            }
        }

        private static void LogError(string step, Exception exception)
        {
            try
            {
                string stackTrace = exception.StackTrace ?? string.Empty;
                LogEvent(
                    "window-monitor-error",
                    Fields(
                        "step", step,
                        "errorType", exception.GetType().FullName ?? exception.GetType().Name,
                        "errorMessage", exception.Message ?? string.Empty,
                        "stackTrace", stackTrace.Length > 3000 ? stackTrace.Substring(0, 3000) : stackTrace));
            }
            catch
            {
                // Diagnóstico nunca deve escapar para os hooks.
            }
        }

        private static void LogErrorText(string step, string message)
        {
            try
            {
                LogEvent(
                    "window-monitor-error",
                    Fields("step", step, "errorMessage", message ?? string.Empty));
            }
            catch
            {
                // Diagnóstico nunca deve escapar para os hooks.
            }
        }

        private static string Hex(IntPtr handle)
        {
            return "0x" + handle.ToInt64().ToString("X", CultureInfo.InvariantCulture);
        }

        private sealed class ThreadHookRegistration
        {
            internal uint ThreadId;
            internal IntPtr Handle;
            internal CbtProc Procedure;
        }
    }
}
