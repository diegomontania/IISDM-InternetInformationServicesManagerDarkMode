using System;

namespace IisDark.Hook
{
    public sealed class IisDarkDomainManager : AppDomainManager
    {
        public override void InitializeNewDomain(AppDomainSetup appDomainInfo)
        {
            bool baseInitializationSucceeded = false;
            try
            {
                base.InitializeNewDomain(appDomainInfo);
                baseInitializationSucceeded = true;
            }
            catch (Exception exception)
            {
                HookDiagnostics.TryWriteError("base-initialize", exception);
            }

            try
            {
                HookDiagnostics.WriteDomainInitialized(baseInitializationSucceeded);
            }
            catch (Exception exception)
            {
                HookDiagnostics.TryWriteError("write-domain-initialized", exception);
            }

            try
            {
                Environment.SetEnvironmentVariable(HookContract.AssemblyEnvironmentVariable, null);
                Environment.SetEnvironmentVariable(HookContract.TypeEnvironmentVariable, null);
            }
            catch (Exception exception)
            {
                HookDiagnostics.TryWriteError("clear-environment", exception);
            }

            if (AppDomain.CurrentDomain.IsDefaultAppDomain())
            {
                try
                {
                    WindowMonitor.Start();
                }
                catch (Exception exception)
                {
                    HookDiagnostics.TryWriteError("window-monitor-start", exception);
                }
            }
        }
    }
}
