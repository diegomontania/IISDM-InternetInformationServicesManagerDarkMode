using System.Diagnostics;

namespace IisDark.Launcher
{
    internal static class ProcessStartInfoFactory
    {
        internal static ProcessStartInfo Create(
            string executablePath,
            string workingDirectory,
            bool enableTheme,
            string hookAssemblyFullName,
            string runId)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = string.Empty,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false
            };

            startInfo.EnvironmentVariables.Remove(HookContract.AssemblyEnvironmentVariable);
            startInfo.EnvironmentVariables.Remove(HookContract.TypeEnvironmentVariable);
            startInfo.EnvironmentVariables.Remove(HookContract.RunIdEnvironmentVariable);

            if (enableTheme)
            {
                startInfo.EnvironmentVariables[HookContract.AssemblyEnvironmentVariable] = hookAssemblyFullName;
                startInfo.EnvironmentVariables[HookContract.TypeEnvironmentVariable] = HookContract.ManagerTypeName;
                startInfo.EnvironmentVariables[HookContract.RunIdEnvironmentVariable] = runId;
            }

            return startInfo;
        }
    }
}
