using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;

namespace IisDark.Tests
{
    internal static class TestPaths
    {
        private static readonly Lazy<string> RepositoryRootValue = new Lazy<string>(FindRepositoryRoot);
        private static readonly Lazy<string> ConfigurationValue = new Lazy<string>(FindConfiguration);

        public static string RepositoryRoot
        {
            get { return RepositoryRootValue.Value; }
        }

        public static string Configuration
        {
            get { return ConfigurationValue.Value; }
        }

        public static string TestHostDirectory
        {
            get
            {
                return Path.Combine(
                    RepositoryRoot,
                    "tests",
                    "IisDark.TestHost",
                    "bin",
                    Configuration,
                    "net48");
            }
        }

        public static string TestHostExecutable
        {
            get { return Path.Combine(TestHostDirectory, "IisDark.TestHost.exe"); }
        }

        public static string TestHostConfig
        {
            get { return TestHostExecutable + ".config"; }
        }

        public static string HookAssembly
        {
            get { return Path.Combine(TestHostDirectory, "IisDark.Hook.dll"); }
        }

        public static string HookAssemblyFullName
        {
            get { return AssemblyName.GetAssemblyName(HookAssembly).FullName; }
        }

        public static string LauncherExecutable
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "IisDark.Launcher.exe"); }
        }

        public static string TestLogDirectory
        {
            get { return Path.Combine(RepositoryRoot, "artifacts", "test-logs"); }
        }

        public static string HookLogPath(int processId)
        {
            return Path.Combine(
                TestLogDirectory,
                "hook-" + processId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".log");
        }

        public static string CreateTemporaryDirectory()
        {
            string path = Path.Combine(
                RepositoryRoot,
                "artifacts",
                "tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        public static void DeleteDirectoryQuietly(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
                // Limpeza de teste é melhor esforço.
            }
        }

        public static bool WaitForFile(string path, int timeoutMilliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
            while (DateTime.UtcNow < deadline)
            {
                if (File.Exists(path))
                {
                    return true;
                }

                Thread.Sleep(25);
            }

            return File.Exists(path);
        }

        public static Dictionary<string, string> ReadKeyValueFile(string path)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(path))
            {
                int separator = line.IndexOf('=');
                if (separator > 0)
                {
                    values[line.Substring(0, separator)] = line.Substring(separator + 1);
                }
            }

            return values;
        }

        private static string FindRepositoryRoot()
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            while (!string.IsNullOrEmpty(directory))
            {
                if (File.Exists(Path.Combine(directory, "IisDark.sln")))
                {
                    return directory;
                }

                DirectoryInfo parent = Directory.GetParent(directory);
                directory = parent == null ? null : parent.FullName;
            }

            throw new InvalidOperationException("Não foi possível localizar IisDark.sln a partir de " + AppDomain.CurrentDomain.BaseDirectory);
        }

        private static string FindConfiguration()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            DirectoryInfo configurationDirectory = Directory.GetParent(baseDirectory);
            if (configurationDirectory == null)
            {
                throw new InvalidOperationException("Diretório de build não reconhecido: " + baseDirectory);
            }

            return configurationDirectory.Name;
        }
    }
}
