using System;
using System.IO;

namespace IisDark.Launcher
{
    internal static class InetMgrLocator
    {
        internal static bool TryResolve(string systemDirectory, out string executablePath, out string error)
        {
            executablePath = null;
            error = null;
            if (string.IsNullOrWhiteSpace(systemDirectory) || !Path.IsPathRooted(systemDirectory))
            {
                error = "O diretório do sistema precisa ser um caminho absoluto.";
                return false;
            }

            try
            {
                string candidate = Path.GetFullPath(
                    Path.Combine(systemDirectory, "inetsrv", "InetMgr.exe"));
                if (!File.Exists(candidate))
                {
                    error = "InetMgr.exe não encontrado em " + candidate;
                    return false;
                }

                executablePath = candidate;
                return true;
            }
            catch (Exception exception)
            {
                error = "Falha ao resolver InetMgr.exe: " + exception.Message;
                return false;
            }
        }
    }
}
