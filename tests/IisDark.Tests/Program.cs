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
            Environment.SetEnvironmentVariable("IISDARK_CONTROL_BRIDGE", null);
            Environment.SetEnvironmentVariable("IISDARK_VISUAL_TRIGGER", null);
            try
            {
                foreach (string logFile in Directory.GetFiles(TestPaths.TestLogDirectory, "*.log"))
                {
                    File.Delete(logFile);
                }
            }
            catch
            {
                // Logs antigos não impedem a suíte; cada teste filtra pelo seu runId.
            }

            List<KeyValuePair<string, Action>> tests = new List<KeyValuePair<string, Action>>
            {
                Test("Hook registra processo, runtime e assembly", HookIntegrationTests.InitializeNewDomain_RegistersProcessRuntimeAndAssembly),
                Test("Hook é chamado para cada AppDomain", HookIntegrationTests.InitializeNewDomain_IsCalledForEachAppDomain),
                Test("Sem variáveis, o Hook não é carregado", HookIntegrationTests.WithoutManagerEnvironment_DoesNotLoadHook),
                Test("PE sintético x64 é aceito", PeInspectorTests.IsAmd64_AcceptsSyntheticAmd64Image),
                Test("PE i386 e inválido são rejeitados", PeInspectorTests.IsAmd64_RejectsI386AndInvalidHeaders),
                Test("InetMgr instalado é x64", PeInspectorTests.InstalledInetMgr_IsAmd64),
                Test("CLI padrão pede tema", CommandLineOptionsTests.Default_RequestsTheme),
                Test("CLI --no-theme desliga tema", CommandLineOptionsTests.NoTheme_DisablesTheme),
                Test("CLI --help tem precedência", CommandLineOptionsTests.Help_IgnoresOtherArguments),
                Test("CLI desconhecida falha", CommandLineOptionsTests.Unknown_ReturnsError),
                Test("Localiza InetMgr em inetsrv", InetMgrLocatorTests.Resolve_FindsExeUnderInetsrv),
                Test("Rejeita InetMgr ausente ou diretório relativo", InetMgrLocatorTests.Resolve_FailsForMissingOrRelativeDirectory),
                Test("Hook compilado tem nome forte e identidade", HookInspectorTests.TryRead_AcceptsBuiltStrongNamedHook),
                Test("Hook ausente, versão ou nome errados falham", HookInspectorTests.TryRead_RejectsMissingWrongVersionAndWrongName),
                Test("Sondagem classifica tipo e construtor", AssemblyProbeTests.Probe_LoadsAssemblyAndClassifiesManagerType),
                Test("Sondagem usa apenas o ApplicationBase do alvo", AssemblyProbeTests.Probe_UsesOnlyTargetApplicationBase),
                Test("Prefight falha quando Hook não existe", HookPreflightTests.Check_UnavailableWhenHookFileIsMissing),
                Test("Prefight aceita Hook no contexto do alvo", HookPreflightTests.Check_AvailableWhenHookResolvesInTargetContext),
                Test("Prefight rejeita resolução fora das raízes permitidas", HookPreflightTests.Check_RejectsHookResolvedOutsideAllowedRoots),
                Test("Prefight respeita fronteira de diretório", HookPreflightTests.IsLocationAllowed_RequiresDirectoryBoundary),
                Test("Compatibilidade aceita apenas .NET Framework 4.8 no CLR 4", ClrCompatibilityTests.IsSupported_AcceptsOnlyNetFramework48WithMajorFour),
                Test("StartInfo remove variáveis herdadas sem tema", ProcessStartInfoFactoryTests.Create_RemovesInheritedHookVariablesWhenThemeIsOff),
                Test("StartInfo define variáveis exatas com tema", ProcessStartInfoFactoryTests.Create_SetsExactHookEnvironmentWhenThemeIsOn),
                Test("Launcher inicia alvo sem tema", LauncherRunnerTests.NoTheme_StartsTargetWithoutHookEnvironment),
                Test("Launcher usa fallback quando Hook falta", LauncherRunnerTests.MissingHook_FallsBackAndStartsTargetWithoutTheme),
                Test("Launcher inicia alvo com Hook", LauncherRunnerTests.ThemeRequested_StartsTargetWithHook),
                Test("Launcher exige elevação para tema", LauncherRunnerTests.ThemeRequested_RequiresElevation),
                Test("Monitor registra CBT, WinEvent, threads e shutdown", WindowMonitorIntegrationTests.WindowMonitor_RecordsCbtCreateDestroyAndWinEvent),
                Test("Monitor inicia só no AppDomain padrão", WindowMonitorIntegrationTests.WindowMonitor_StartsOnlyInDefaultAppDomain),
                Test("Monitor trata hook de thread encerrada", WindowMonitorIntegrationTests.WindowMonitor_RecordsRemovalAttemptForExitedThread),
                Test("Ponte resolve controles em momento posterior", ControlBridgeIntegrationTests.ControlBridge_LateResolvesControlsOnOwnerThread),
                Test("Subclasse em HCBT perde a cadeia no WinForms", ControlBridgeIntegrationTests.ControlBridge_CreationInstallLosesChainAfterWinFormsWndProc),
                Test("Sonda registra a primeira mensagem que resolve FromHandle", ControlBridgeIntegrationTests.ControlBridge_FromHandleTimingReportsFirstMessage),
                Test("Prova visual cobre janela, diálogo e filhos sem clarão", VisualProofIntegrationTests.VisualProof_CombinedThemesWindowDialogAndChildren),
                Test("Pontos de mensagem isolados têm limites de cobertura", VisualProofIntegrationTests.VisualProof_MessagePointsShowTimingLimits),
                Test("Ciclo de vida visual coexiste com hooks e subclasses de terceiros", LifecycleIntegrationTests.Lifecycle_VisualSubclassCoexistsWithThirdPartyHooksAndSubclasses),
                Test("Ciclo de vida late encaminha WM_NCDESTROY para subclasse externa", LifecycleIntegrationTests.Lifecycle_LateSubclassChainForwardsNcDestroyToThirdPartySubclass),
                Test("Motor classifica e tematiza controles adicionados depois", ThemeEngineIntegrationTests.ThemeEngine_ClassifiesControlsAndThemesThoseAddedLater),
                Test("Controles complexos ficam escuros e classificados", ComplexControlsIntegrationTests.ComplexControls_ThemeAndStateCoverage),
                Test("Estresse de Forms, threads e recursos não vaza nem falha", StabilityStressIntegrationTests.Stability_RepeatedFormsThreadsAndResources),
                Test("Tabela de cores do IIS e reaplicada apos Reset", ColorResetIntegrationTests.ThemeColorTable_ReappliesAfterServiceReset),
                Test("MessageBox nativa fica escura e mantem o OK", MessageBoxIntegrationTests.MessageBox_IsDarkAndClickable),
                Test("ColorDialog nativo fica escuro e fecha", CommonDialogIntegrationTests.ColorDialog_IsDarkAndCloses),
                Test("FontDialog nativo recebe tema parcial e fecha", CommonDialogIntegrationTests.FontDialog_IsPartiallyDarkAndCloses),
        Test("OpenFileDialog moderno segue o tema de aplicativo e fecha", CommonDialogIntegrationTests.FileDialog_RespectsAppThemeAndCloses)
            };

            return TestRunner.Run(tests);
        }

        private static KeyValuePair<string, Action> Test(string name, Action action)
        {
            return new KeyValuePair<string, Action>(name, action);
        }
    }
}
