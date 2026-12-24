using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using IisDark.Diagnostics;

namespace IisDark.Launcher
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            CommandLineOptions options = CommandLineOptions.Parse(args);
            if (options.ShowHelp)
            {
                PrintUsage();
                return 0;
            }

            if (options.Error != null)
            {
                Console.Error.WriteLine(options.Error);
                PrintUsage();
                return 1;
            }

            try
            {
                if (!Environment.Is64BitProcess)
                {
                    string architectureError = "O IisDark.Launcher precisa ser executado como processo x64.";
                    WriteStartupError(architectureError);
                    Console.Error.WriteLine(architectureError);
                    return 1;
                }

                string targetPath;
                string targetError;
                if (!InetMgrLocator.TryResolve(Environment.SystemDirectory, out targetPath, out targetError))
                {
                    WriteStartupError(targetError);
                    Console.Error.WriteLine(targetError);
                    return 1;
                }

                LauncherRunner runner = new LauncherRunner(
                    Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),
                    targetPath,
                    Assembly.GetExecutingAssembly().GetName().Version,
                    IsElevated());
                LauncherRunResult result = runner.Execute(options.ThemeRequested);
                Console.WriteLine(result.Message);
                return result.ExitCode;
            }
            catch (Exception exception)
            {
                string message = "Falha inesperada do Launcher: " + exception.Message;
                WriteStartupError(message);
                Console.Error.WriteLine(message);
                return 1;
            }
        }

        private static bool IsElevated()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static void WriteStartupError(string message)
        {
            DiagnosticLog.TryWrite(
                "launcher",
                "launcher-startup-error",
                new Dictionary<string, string>
                {
                    { "reason", message }
                });
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Uso: IisDark.Launcher [--no-theme] [--help]");
            Console.WriteLine("  sem opções  valida o Hook e inicia o IIS Manager com o tema; usa fallback sem tema se a validação falhar");
            Console.WriteLine("  --no-theme  inicia o IIS Manager sem o Hook");
            Console.WriteLine("  --help      mostra esta ajuda");
            Console.WriteLine("Códigos de saída: 0 iniciado; 2 iniciado sem tema por fallback; 1 falha.");
        }
    }
}
