using System;
using System.Collections.Generic;
using System.IO;

namespace IisDark.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            Directory.CreateDirectory(TestPaths.TestLogDirectory);
            Environment.SetEnvironmentVariable("IISDARK_TEST_MODE", "1");
            Environment.SetEnvironmentVariable("IISDARK_TEST_LOG_DIR", TestPaths.TestLogDirectory);

            List<KeyValuePair<string, Action>> tests = new List<KeyValuePair<string, Action>>
            {
                Test("Hook registra processo, runtime e assembly", HookIntegrationTests.InitializeNewDomain_RegistersProcessRuntimeAndAssembly),
                Test("Hook é chamado para cada AppDomain", HookIntegrationTests.InitializeNewDomain_IsCalledForEachAppDomain),
                Test("Sem variáveis, o Hook não é carregado", HookIntegrationTests.WithoutManagerEnvironment_DoesNotLoadHook)
            };

            return TestRunner.Run(tests);
        }

        private static KeyValuePair<string, Action> Test(string name, Action action)
        {
            return new KeyValuePair<string, Action>(name, action);
        }
    }
}
