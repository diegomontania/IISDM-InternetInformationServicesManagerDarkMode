using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using IisDark.Diagnostics;

namespace IisDark.Hook
{
    internal static class HookDiagnostics
    {
        internal static void WriteDomainInitialized(bool baseInitializationSucceeded)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            string processPath = Safe(
                () => NativeMethods.TryGetCurrentProcessPath() ?? "unavailable");
            string userName = "unavailable";
            string isElevated = "unavailable";
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    userName = identity.Name ?? string.Empty;
                    isElevated = new WindowsPrincipal(identity)
                        .IsInRole(WindowsBuiltInRole.Administrator)
                        .ToString();
                }
            }
            catch
            {
                // Os campos permanecem "unavailable" se o token não puder ser consultado.
            }

            FileVersionInfo processVersion = null;
            if (!string.Equals(processPath, "unavailable", StringComparison.Ordinal))
            {
                try
                {
                    processVersion = FileVersionInfo.GetVersionInfo(processPath);
                }
                catch
                {
                    processVersion = null;
                }
            }

            FileVersionInfo capturedVersion = processVersion;
            string capturedUserName = userName;
            string capturedIsElevated = isElevated;
            Add(fields, "pid", () => unchecked((int)NativeMethods.GetCurrentProcessId()).ToString(CultureInfo.InvariantCulture));
            Add(fields, "processPath", () => processPath);
            Add(fields, "processFileVersion", () => capturedVersion == null ? "unavailable" : capturedVersion.FileVersion);
            Add(fields, "processProductVersion", () => capturedVersion == null ? "unavailable" : capturedVersion.ProductVersion);
            Add(fields, "userName", () => capturedUserName);
            Add(fields, "isElevated", () => capturedIsElevated);
            Add(fields, "runId", () => Environment.GetEnvironmentVariable(HookContract.RunIdEnvironmentVariable) ?? "none");
            Add(fields, "domainId", () => AppDomain.CurrentDomain.Id.ToString(CultureInfo.InvariantCulture));
            Add(fields, "appDomain", () => AppDomain.CurrentDomain.FriendlyName);
            Add(fields, "isDefaultAppDomain", () => AppDomain.CurrentDomain.IsDefaultAppDomain().ToString());
            Add(fields, "domainManagerType", () => DomainManagerType());
            Add(fields, "managedThreadId", () => Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture));
            Add(fields, "nativeThreadId", () => NativeMethods.GetCurrentThreadId().ToString(CultureInfo.InvariantCulture));
            Add(fields, "apartmentState", () => Thread.CurrentThread.GetApartmentState().ToString());
            Add(fields, "isThreadPoolThread", () => Thread.CurrentThread.IsThreadPoolThread.ToString());
            Add(fields, "synchronizationContextPresent", () => (SynchronizationContext.Current != null).ToString());
            Add(fields, "clrVersion", () => Environment.Version.ToString());
            Add(fields, "frameworkDescription", () => RuntimeInformation.FrameworkDescription);
            Add(fields, "runtimeSupported", () => ClrCompatibility.IsSupported(
                RuntimeInformation.FrameworkDescription,
                Environment.Version.Major).ToString());
            Add(fields, "processArchitecture", () => RuntimeInformation.ProcessArchitecture.ToString());
            Add(fields, "osArchitecture", () => RuntimeInformation.OSArchitecture.ToString());
            Add(fields, "osDescription", () => RuntimeInformation.OSDescription);
            Add(fields, "is64BitProcess", () => Environment.Is64BitProcess.ToString());
            Add(fields, "is64BitOperatingSystem", () => Environment.Is64BitOperatingSystem.ToString());
            Add(fields, "assemblyFullName", () => typeof(IisDarkDomainManager).Assembly.FullName);
            Add(fields, "assemblyLocation", () => typeof(IisDarkDomainManager).Assembly.Location);
            Add(fields, "applicationBase", () => AppDomain.CurrentDomain.SetupInformation.ApplicationBase ?? string.Empty);
            Add(fields, "managerType", () => typeof(IisDarkDomainManager).AssemblyQualifiedName);
            Add(fields, "envAsmPresentBeforeClear", () => (Environment.GetEnvironmentVariable(HookContract.AssemblyEnvironmentVariable) != null).ToString());
            Add(fields, "envTypePresentBeforeClear", () => (Environment.GetEnvironmentVariable(HookContract.TypeEnvironmentVariable) != null).ToString());
            Add(fields, "baseInitializationSucceeded", () => baseInitializationSucceeded.ToString());

            TryWrite("domain-initialized", fields);
        }

        internal static void TryWriteError(string step, Exception exception)
        {
            try
            {
                Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
                fields["step"] = step;
                fields["errorType"] = exception.GetType().FullName ?? exception.GetType().Name;
                fields["errorMessage"] = exception.Message ?? string.Empty;
                string stackTrace = exception.StackTrace ?? string.Empty;
                fields["stackTrace"] = stackTrace.Length > 4000 ? stackTrace.Substring(0, 4000) : stackTrace;
                DiagnosticLog.TryWrite("hook", "hook-error", fields);
            }
            catch
            {
                // Callbacks de inicialização não podem propagar falhas de diagnóstico.
            }
        }

        private static void TryWrite(string eventName, Dictionary<string, string> fields)
        {
            try
            {
                DiagnosticLog.TryWrite("hook", eventName, fields);
            }
            catch
            {
                // Callbacks de inicialização não podem propagar falhas de diagnóstico.
            }
        }

        private static string DomainManagerType()
        {
            AppDomainManager manager = AppDomain.CurrentDomain.DomainManager;
            if (manager == null)
            {
                return "null";
            }

            Type type = manager.GetType();
            return type.AssemblyQualifiedName ?? type.FullName ?? "unknown";
        }

        private static void Add(Dictionary<string, string> fields, string key, Func<string> valueFactory)
        {
            fields[key] = Safe(valueFactory);
        }

        private static string Safe(Func<string> valueFactory)
        {
            try
            {
                return valueFactory() ?? string.Empty;
            }
            catch (Exception exception)
            {
                return "unavailable:" + exception.GetType().Name;
            }
        }
    }
}
