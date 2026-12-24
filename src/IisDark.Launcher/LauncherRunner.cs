using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using IisDark.Diagnostics;

namespace IisDark.Launcher
{
    internal sealed class LauncherRunner
    {
        internal const int ExitStarted = 0;
        internal const int ExitFailed = 1;
        internal const int ExitStartedWithoutThemeFallback = 2;

        private readonly string launcherDirectory;
        private readonly string targetPath;
        private readonly string targetDirectory;
        private readonly Version launcherVersion;
        private readonly bool isElevated;
        private readonly string[] allowedHookLocationRoots;

        internal LauncherRunner(
            string launcherDirectory,
            string targetPath,
            Version launcherVersion,
            bool isElevated,
            string[] allowedHookLocationRoots = null)
        {
            this.launcherDirectory = Path.GetFullPath(launcherDirectory);
            this.targetPath = Path.GetFullPath(targetPath);
            this.targetDirectory = Path.GetDirectoryName(this.targetPath);
            this.launcherVersion = launcherVersion;
            this.isElevated = isElevated;
            this.allowedHookLocationRoots = allowedHookLocationRoots ?? BuildDefaultAllowedRoots(this.targetDirectory);
        }

        internal LauncherRunResult Execute(bool themeRequested)
        {
            string runId = Guid.NewGuid().ToString("N");
            Dictionary<string, string> startFields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "pid", unchecked((int)NativeMethods.GetCurrentProcessId()).ToString(CultureInfo.InvariantCulture) },
                { "launcherPath", typeof(LauncherRunner).Assembly.Location },
                { "launcherVersion", launcherVersion == null ? string.Empty : launcherVersion.ToString() },
                { "isElevated", isElevated.ToString() },
                { "frameworkDescription", RuntimeInformation.FrameworkDescription },
                { "targetPath", targetPath },
                { "themeRequested", themeRequested.ToString() },
                { "runId", runId }
            };
            WriteLauncherEvent("launcher-start", startFields);

            if (!File.Exists(targetPath))
            {
                return Failure(themeRequested, runId, "InetMgr.exe não encontrado em " + targetPath);
            }

            string fallbackReason = null;
            bool themeEnabled = false;
            HookAssemblyMetadata hook = null;

            if (themeRequested)
            {
                if (!isElevated)
                {
                    string reason = "O Launcher não está elevado; o tema não pode ser carregado.";
                    WriteLauncherEvent("launch-refused", new Dictionary<string, string>
                    {
                        { "runId", runId },
                        { "reason", reason }
                    });
                    return Failure(themeRequested, runId, reason);
                }

                if (!ClrCompatibility.IsSupported(
                    RuntimeInformation.FrameworkDescription,
                    Environment.Version.Major))
                {
                    fallbackReason = "Runtime incompatível com o Hook: "
                        + RuntimeInformation.FrameworkDescription;
                }
                else
                {
                    string peError;
                    if (!PeInspector.IsAmd64(targetPath, out peError))
                    {
                        fallbackReason = "InetMgr.exe não passou na validação x64: " + peError;
                    }
                    else
                    {
                        string hookPath = Path.Combine(
                            launcherDirectory,
                            "hook",
                            HookContract.AssemblySimpleName + ".dll");
                        HookAvailability availability = HookPreflight.Check(
                            hookPath,
                            launcherVersion,
                            launcherDirectory,
                            allowedHookLocationRoots);
                        Dictionary<string, string> preflightFields = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            { "runId", runId },
                            { "hookPath", hookPath },
                            { "available", availability.IsAvailable.ToString() },
                            { "reason", availability.Reason ?? string.Empty },
                            { "resolvedLocation", availability.ResolvedLocation ?? string.Empty }
                        };
                        WriteLauncherEvent("hook-preflight", preflightFields);

                        if (availability.IsAvailable)
                        {
                            themeEnabled = true;
                            hook = availability.Hook;
                        }
                        else
                        {
                            fallbackReason = availability.Reason ?? "Hook indisponível.";
                        }
                    }
                }
            }

            if (fallbackReason != null)
            {
                WriteLauncherEvent("launch-fallback", new Dictionary<string, string>
                {
                    { "runId", runId },
                    { "reason", fallbackReason }
                });
            }

            ProcessStartInfo startInfo = ProcessStartInfoFactory.Create(
                targetPath,
                targetDirectory,
                themeEnabled,
                hook == null ? null : hook.FullName,
                runId);

            int processId;
            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        return Failure(themeRequested, runId, "Process.Start não retornou um processo.");
                    }

                    processId = process.Id;
                }
            }
            catch (Exception exception)
            {
                return Failure(themeRequested, runId, "Falha ao iniciar InetMgr.exe: " + exception.Message);
            }

            string actualPath;
            int queryError;
            bool actualPathAvailable = TryReadLaunchedPath(processId, out actualPath, out queryError);
            bool pathVerified = actualPathAvailable
                && string.Equals(
                    Path.GetFullPath(actualPath),
                    targetPath,
                    StringComparison.OrdinalIgnoreCase);

            Dictionary<string, string> launchedFields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "runId", runId },
                { "pid", processId.ToString(CultureInfo.InvariantCulture) },
                { "themeEnabled", themeEnabled.ToString() },
                { "pathVerified", pathVerified.ToString() },
                { "actualPath", actualPath ?? string.Empty },
                { "hookAssemblyFullName", hook == null ? string.Empty : hook.FullName },
                { "hookTypeName", hook == null ? string.Empty : hook.TypeName }
            };
            WriteLauncherEvent("launched", launchedFields);

            if (!actualPathAvailable)
            {
                WriteLauncherEvent("path-verification-failed", new Dictionary<string, string>
                {
                    { "runId", runId },
                    { "pid", processId.ToString(CultureInfo.InvariantCulture) },
                    { "win32Error", queryError.ToString(CultureInfo.InvariantCulture) },
                    { "expectedPath", targetPath }
                });
            }
            else if (!pathVerified)
            {
                WriteLauncherEvent("path-verification-failed", new Dictionary<string, string>
                {
                    { "runId", runId },
                    { "pid", processId.ToString(CultureInfo.InvariantCulture) },
                    { "actualPath", actualPath },
                    { "expectedPath", targetPath }
                });
            }

            LauncherRunResult result = new LauncherRunResult
            {
                ExitCode = pathVerified
                    ? (themeRequested && !themeEnabled ? ExitStartedWithoutThemeFallback : ExitStarted)
                    : ExitFailed,
                Started = true,
                ThemeRequested = themeRequested,
                ThemeEnabled = themeEnabled,
                TargetProcessId = processId,
                ActualPath = actualPath,
                Reason = fallbackReason,
                RunId = runId
            };

            if (pathVerified)
            {
                result.Message = themeEnabled
                    ? "IIS Manager iniciado com o Hook (PID " + processId.ToString(CultureInfo.InvariantCulture) + ")."
                    : "IIS Manager iniciado sem o Hook"
                        + (fallbackReason == null ? "." : " por fallback: " + fallbackReason);
            }
            else
            {
                result.Message = "O IIS Manager foi iniciado (PID "
                    + processId.ToString(CultureInfo.InvariantCulture)
                    + "), mas o caminho do processo não pôde ser confirmado.";
            }

            return result;
        }

        private LauncherRunResult Failure(bool themeRequested, string runId, string reason)
        {
            WriteLauncherEvent("launch-failed", new Dictionary<string, string>
            {
                { "runId", runId },
                { "reason", reason }
            });
            return new LauncherRunResult
            {
                ExitCode = ExitFailed,
                Started = false,
                ThemeRequested = themeRequested,
                ThemeEnabled = false,
                Reason = reason,
                RunId = runId,
                Message = reason
            };
        }

        private static bool TryReadLaunchedPath(int processId, out string actualPath, out int queryError)
        {
            queryError = 0;
            actualPath = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (NativeMethods.TryGetProcessPath(processId, out actualPath, out queryError))
                {
                    return true;
                }

                Thread.Sleep(20);
            }

            return false;
        }

        private static string[] BuildDefaultAllowedRoots(string targetDirectory)
        {
            string windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string gacRoot = Path.Combine(windowsDirectory, "Microsoft.NET", "assembly");
            return new[] { gacRoot, targetDirectory };
        }

        private static void WriteLauncherEvent(string eventName, Dictionary<string, string> fields)
        {
            DiagnosticLog.TryWrite("launcher", eventName, fields);
        }
    }
}
