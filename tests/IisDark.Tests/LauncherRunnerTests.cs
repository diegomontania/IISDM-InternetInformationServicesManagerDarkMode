using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class LauncherRunnerTests
    {
        public static void NoTheme_StartsTargetWithoutHookEnvironment()
        {
            RunScenario(false, false, false, delegate(LauncherScenario scenario, LauncherRunResult result)
            {
                Assert.AreEqual(LauncherRunner.ExitStarted, result.ExitCode);
                Assert.IsTrue(result.Started);
                Assert.IsFalse(result.ThemeEnabled);
                Assert.IsNull(result.Reason);
                Assert.IsTrue(string.Equals(scenario.TargetPath, result.ActualPath, StringComparison.OrdinalIgnoreCase));
                Dictionary<string, string> report = scenario.ReadReport();
                Assert.AreEqual("False", report["envAsmAfterClr"]);
                Assert.AreEqual("False", report["envTypeAfterClr"]);
            });
        }

        public static void MissingHook_FallsBackAndStartsTargetWithoutTheme()
        {
            RunScenario(true, true, false, delegate(LauncherScenario scenario, LauncherRunResult result)
            {
                Assert.AreEqual(LauncherRunner.ExitStartedWithoutThemeFallback, result.ExitCode);
                Assert.IsTrue(result.Started);
                Assert.IsTrue(result.ThemeRequested);
                Assert.IsFalse(result.ThemeEnabled);
                Assert.IsNotNull(result.Reason);
                Assert.IsTrue(result.Reason.Contains("não encontrado"), result.Reason);
                Assert.IsTrue(string.Equals(scenario.TargetPath, result.ActualPath, StringComparison.OrdinalIgnoreCase));
                Dictionary<string, string> report = scenario.ReadReport();
                Assert.AreEqual("False", report["envAsmAfterClr"]);
                Assert.AreEqual("False", report["envTypeAfterClr"]);
            });
        }

        public static void ThemeRequested_StartsTargetWithHook()
        {
            RunScenario(true, true, true, delegate(LauncherScenario scenario, LauncherRunResult result)
            {
                Assert.AreEqual(LauncherRunner.ExitStarted, result.ExitCode, result.Message);
                Assert.IsTrue(result.Started);
                Assert.IsTrue(result.ThemeRequested);
                Assert.IsTrue(result.ThemeEnabled);
                Assert.IsNull(result.Reason);
                Assert.IsTrue(string.Equals(scenario.TargetPath, result.ActualPath, StringComparison.OrdinalIgnoreCase));

                Dictionary<string, string> report = scenario.ReadReport();
                Assert.AreEqual("False", report["envAsmAfterClr"]);
                Assert.AreEqual("False", report["envTypeAfterClr"]);
                Assert.AreEqual(result.RunId, report["runId"]);

                List<Dictionary<string, string>> records = ReadHookRecords(result.RunId);
                Assert.IsTrue(records.Count >= 1, "O Hook não registrou o runId do Launcher.");
                Assert.AreEqual("domain-initialized", records[0]["event"]);
                Assert.IsTrue(
                    records[0]["processPath"].EndsWith("InetMgr.exe", StringComparison.OrdinalIgnoreCase),
                    records[0]["processPath"]);
            });
        }

        public static void ThemeRequested_RequiresElevation()
        {
            LauncherScenario scenario = new LauncherScenario(withLauncherHook: true, withTargetHook: true);
            try
            {
                LauncherRunner runner = new LauncherRunner(
                    scenario.LauncherDirectory,
                    scenario.TargetPath,
                    typeof(CommandLineOptions).Assembly.GetName().Version,
                    isElevated: false);

                LauncherRunResult result = runner.Execute(themeRequested: true);
                Assert.AreEqual(LauncherRunner.ExitFailed, result.ExitCode);
                Assert.IsFalse(result.Started);
                Assert.IsNotNull(result.Reason);
                Assert.IsTrue(result.Reason.Contains("elevado"), result.Reason);
            }
            finally
            {
                scenario.Dispose();
            }
        }

        private static void RunScenario(
            bool themeRequested,
            bool isElevated,
            bool installHook,
            Action<LauncherScenario, LauncherRunResult> verify)
        {
            LauncherScenario scenario = new LauncherScenario(installHook, installHook);
            string previousReport = Environment.GetEnvironmentVariable("IISDARK_TESTHOST_REPORT");
            string previousHold = Environment.GetEnvironmentVariable("IISDARK_TESTHOST_HOLD_MS");
            Process targetProcess = null;
            try
            {
                Environment.SetEnvironmentVariable("IISDARK_TESTHOST_REPORT", scenario.ReportPath);
                Environment.SetEnvironmentVariable("IISDARK_TESTHOST_HOLD_MS", "500");

                LauncherRunner runner = new LauncherRunner(
                    scenario.LauncherDirectory,
                    scenario.TargetPath,
                    typeof(CommandLineOptions).Assembly.GetName().Version,
                    isElevated,
                    new[] { scenario.LauncherDirectory });

                LauncherRunResult result = runner.Execute(themeRequested);
                Assert.IsNotNull(result, "LauncherRunner.Execute retornou null.");

                if (result.TargetProcessId.HasValue)
                {
                    targetProcess = Process.GetProcessById(result.TargetProcessId.Value);
                    Assert.IsTrue(targetProcess.WaitForExit(10000), "O alvo de teste não terminou em 10 s.");
                    targetProcess.WaitForExit();
                }

                verify(scenario, result);
            }
            finally
            {
                if (targetProcess != null)
                {
                    try
                    {
                        if (!targetProcess.HasExited)
                        {
                            targetProcess.Kill();
                        }
                    }
                    catch
                    {
                        // Limpeza de teste é melhor esforço.
                    }

                    targetProcess.Dispose();
                }

                Environment.SetEnvironmentVariable("IISDARK_TESTHOST_REPORT", previousReport);
                Environment.SetEnvironmentVariable("IISDARK_TESTHOST_HOLD_MS", previousHold);
                scenario.Dispose();
            }
        }

        private static List<Dictionary<string, string>> ReadHookRecords(string runId)
        {
            List<Dictionary<string, string>> matches = new List<Dictionary<string, string>>();
            if (!Directory.Exists(TestPaths.TestLogDirectory))
            {
                return matches;
            }

            foreach (string log in Directory.GetFiles(TestPaths.TestLogDirectory, "hook-*.log"))
            {
                foreach (string line in File.ReadAllLines(log))
                {
                    if (line.Contains("runId=" + runId))
                    {
                        Dictionary<string, string> values = ParseLine(line);
                        if (values.ContainsKey("runId") && values["runId"] == runId)
                        {
                            matches.Add(values);
                        }
                    }
                }
            }

            return matches;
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

        private sealed class LauncherScenario : IDisposable
        {
            public LauncherScenario(bool withLauncherHook, bool withTargetHook)
            {
                string root = TestPaths.CreateTemporaryDirectory();
                LauncherDirectory = Path.Combine(root, "launcher");
                TargetDirectory = Path.Combine(root, "target");
                Directory.CreateDirectory(LauncherDirectory);
                Directory.CreateDirectory(TargetDirectory);
                TargetPath = Path.Combine(TargetDirectory, "InetMgr.exe");
                ReportPath = Path.Combine(TargetDirectory, "report.txt");
                File.Copy(TestPaths.TestHostExecutable, TargetPath);
                File.Copy(TestPaths.LauncherExecutable, Path.Combine(LauncherDirectory, "IisDark.Launcher.exe"));
                if (File.Exists(TestPaths.TestHostConfig))
                {
                    File.Copy(TestPaths.TestHostConfig, TargetPath + ".config");
                }

                if (withLauncherHook)
                {
                    string hookDirectory = Path.Combine(LauncherDirectory, "hook");
                    Directory.CreateDirectory(hookDirectory);
                    File.Copy(TestPaths.HookAssembly, Path.Combine(hookDirectory, "IisDark.Hook.dll"));
                    // O teste passa este diretório como raiz permitida para simular a resolução do GAC.
                    File.Copy(TestPaths.HookAssembly, Path.Combine(LauncherDirectory, "IisDark.Hook.dll"));
                }

                if (withTargetHook)
                {
                    File.Copy(TestPaths.HookAssembly, Path.Combine(TargetDirectory, "IisDark.Hook.dll"));
                }
            }

            public string LauncherDirectory { get; private set; }

            public string TargetDirectory { get; private set; }

            public string TargetPath { get; private set; }

            public string ReportPath { get; private set; }

            public Dictionary<string, string> ReadReport()
            {
                Assert.IsTrue(File.Exists(ReportPath), "O alvo de teste não gravou o relatório.");
                return TestPaths.ReadKeyValueFile(ReportPath);
            }

            public void Dispose()
            {
                TestPaths.DeleteDirectoryQuietly(Path.GetDirectoryName(LauncherDirectory));
            }
        }
    }
}
