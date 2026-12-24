using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class HookIntegrationTests
    {
        private const string ManagerTypeName = "IisDark.Hook.IisDarkDomainManager";

        public static void InitializeNewDomain_RegistersProcessRuntimeAndAssembly()
        {
            string runId = Guid.NewGuid().ToString("N");
            HostResult result = RunTestHost(withManager: true, withSecondDomain: false, runId: runId);

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.IsFalse(result.Report.ContainsKey("envAsmAfterClr") && result.Report["envAsmAfterClr"] == "True",
                "O CLR deveria ter removido APPDOMAIN_MANAGER_ASM antes de Main.");
            Assert.AreEqual(runId, result.Report["runId"]);

            Dictionary<string, string> record = ReadRecord(result.RunId);
            Assert.AreEqual("domain-initialized", record["event"]);
            Assert.AreEqual(result.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), record["pid"]);
            Assert.AreEqual("True", record["isDefaultAppDomain"]);
            Assert.IsTrue(record.ContainsKey("managedThreadId"));
            Assert.IsTrue(record.ContainsKey("nativeThreadId"));
            Assert.AreEqual("X64", record["processArchitecture"]);
            Assert.IsTrue(record["clrVersion"].StartsWith("4.0.30319", StringComparison.Ordinal));
            Assert.IsTrue(record["frameworkDescription"].StartsWith(".NET Framework", StringComparison.Ordinal));
            Assert.AreEqual("True", record["runtimeSupported"]);
            Assert.IsTrue(record.ContainsKey("isElevated"));
            Assert.IsTrue(record.ContainsKey("userName"));
            Assert.IsTrue(
                record["processPath"].EndsWith("IisDark.TestHost.exe", StringComparison.OrdinalIgnoreCase),
                "processPath=" + record["processPath"]);
            Assert.AreEqual(TestPaths.HookAssemblyFullName, record["assemblyFullName"]);
            Assert.IsTrue(
                string.Equals(Path.GetFullPath(TestPaths.HookAssembly), Path.GetFullPath(record["assemblyLocation"]), StringComparison.OrdinalIgnoreCase),
                "assemblyLocation=" + record["assemblyLocation"]);
        }

        public static void InitializeNewDomain_IsCalledForEachAppDomain()
        {
            string runId = Guid.NewGuid().ToString("N");
            HostResult result = RunTestHost(withManager: true, withSecondDomain: true, runId: runId);

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.AreEqual("True", result.Report["secondDomainCreated"]);

            List<Dictionary<string, string>> records = ReadRecords(result.RunId);
            Assert.IsTrue(records.Count >= 2, "Esperava ao menos dois domínios inicializados; recebi " + records.Count);
            Assert.IsTrue(records.Any(record => record["isDefaultAppDomain"] == "True"));

            Dictionary<string, string> second = records.First(record => record["isDefaultAppDomain"] == "False");
            Assert.AreEqual("IisDark.Tests.SecondDomain", second["appDomain"]);
            Assert.AreNotEqual(records[0]["domainId"], second["domainId"]);
        }

        public static void WithoutManagerEnvironment_DoesNotLoadHook()
        {
            string runId = Guid.NewGuid().ToString("N");
            HostResult result = RunTestHost(withManager: false, withSecondDomain: false, runId: runId);

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.IsFalse(result.Report.ContainsKey("envAsmAfterClr") && result.Report["envAsmAfterClr"] == "True");
            Assert.AreEqual(runId, result.Report["runId"]);

            Assert.AreEqual(
                0,
                FindRecords(runId).Count,
                "O Hook não deveria ter sido carregado sem as variáveis de ambiente.");
        }

        private static HostResult RunTestHost(bool withManager, bool withSecondDomain, string runId)
        {
            string reportDirectory = TestPaths.CreateTemporaryDirectory();
            string reportPath = Path.Combine(reportDirectory, "report.txt");
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = TestPaths.TestHostExecutable,
                WorkingDirectory = TestPaths.TestHostDirectory,
                UseShellExecute = false,
                RedirectStandardError = true
            };
            if (withSecondDomain)
            {
                startInfo.Arguments = "--second-domain";
            }

            startInfo.EnvironmentVariables["IISDARK_TESTHOST_REPORT"] = reportPath;
            startInfo.EnvironmentVariables["IISDARK_RUN_ID"] = runId;
            if (withManager)
            {
                startInfo.EnvironmentVariables["APPDOMAIN_MANAGER_ASM"] = TestPaths.HookAssemblyFullName;
                startInfo.EnvironmentVariables["APPDOMAIN_MANAGER_TYPE"] = ManagerTypeName;
            }

            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    Assert.IsNotNull(process);
                    Assert.IsTrue(process.WaitForExit(15000), "O host de teste não terminou em 15 s.");
                    process.WaitForExit();
                    string standardError = process.StandardError.ReadToEnd();

                    Assert.IsTrue(File.Exists(reportPath), "O host de teste não gravou o relatório.");
                    return new HostResult
                    {
                        ProcessId = process.Id,
                        ExitCode = process.ExitCode,
                        StandardError = standardError,
                        Report = TestPaths.ReadKeyValueFile(reportPath),
                        HookLogPath = TestPaths.HookLogPath(process.Id),
                        RunId = runId
                    };
                }
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        private static List<Dictionary<string, string>> ReadRecords(string runId)
        {
            List<Dictionary<string, string>> records = FindRecords(runId);
            if (records.Count == 0)
            {
                Assert.Fail("Nenhum registro com runId=" + runId + " foi encontrado.");
            }

            return records;
        }

        private static List<Dictionary<string, string>> FindRecords(string runId)
        {
            List<Dictionary<string, string>> matches = new List<Dictionary<string, string>>();
            string logDirectory = Path.GetDirectoryName(TestPaths.HookLogPath(0));
            if (!Directory.Exists(logDirectory))
            {
                return matches;
            }

            foreach (string hookLog in Directory.GetFiles(logDirectory, "hook-*.log"))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(hookLog))
                    {
                        Dictionary<string, string> record = ParseLine(line);
                        if (record.ContainsKey("runId") && record["runId"] == runId)
                        {
                            matches.Add(record);
                        }
                    }
                }
                catch (IOException)
                {
                    // Um log pode estar em uso por outro processo; tenta o próximo.
                }
            }

            return matches;
        }

        private static Dictionary<string, string> ReadRecord(string runId)
        {
            return ReadRecords(runId)[0];
        }

        private static Dictionary<string, string> ParseLine(string line)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            int index = 0;
            while (index < line.Length)
            {
                while (index < line.Length && char.IsWhiteSpace(line[index]))
                {
                    index++;
                }

                int keyStart = index;
                while (index < line.Length && line[index] != '=' && !char.IsWhiteSpace(line[index]))
                {
                    index++;
                }

                if (index >= line.Length || line[index] != '=')
                {
                    break;
                }

                string key = line.Substring(keyStart, index - keyStart);
                index++;
                string value;
                if (index < line.Length && line[index] == '"')
                {
                    index++;
                    System.Text.StringBuilder builder = new System.Text.StringBuilder();
                    while (index < line.Length)
                    {
                        char character = line[index++];
                        if (character == '"')
                        {
                            break;
                        }

                        if (character == '\\' && index < line.Length)
                        {
                            char escaped = line[index++];
                            if (escaped == 'n') builder.Append('\n');
                            else if (escaped == 'r') builder.Append('\r');
                            else if (escaped == 't') builder.Append('\t');
                            else builder.Append(escaped);
                        }
                        else
                        {
                            builder.Append(character);
                        }
                    }

                    value = builder.ToString();
                }
                else
                {
                    int valueStart = index;
                    while (index < line.Length && !char.IsWhiteSpace(line[index]))
                    {
                        index++;
                    }

                    value = line.Substring(valueStart, index - valueStart);
                }

                values[key] = value;
            }

            return values;
        }

        private sealed class HostResult
        {
            public int ProcessId;
            public int ExitCode;
            public string StandardError;
            public Dictionary<string, string> Report;
            public string HookLogPath;
            public string RunId;
        }
    }
}
