using System;
using System.Diagnostics;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class ProcessStartInfoFactoryTests
    {
        public static void Create_RemovesInheritedHookVariablesWhenThemeIsOff()
        {
            string previousAssembly = Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_ASM");
            string previousType = Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_TYPE");
            string previousRunId = Environment.GetEnvironmentVariable("IISDARK_RUN_ID");
            string previousBridge = Environment.GetEnvironmentVariable("IISDARK_CONTROL_BRIDGE");
            string previousTrigger = Environment.GetEnvironmentVariable("IISDARK_VISUAL_TRIGGER");
            try
            {
                Environment.SetEnvironmentVariable("APPDOMAIN_MANAGER_ASM", "stale");
                Environment.SetEnvironmentVariable("APPDOMAIN_MANAGER_TYPE", "stale");
                Environment.SetEnvironmentVariable("IISDARK_RUN_ID", "stale");
                Environment.SetEnvironmentVariable("IISDARK_CONTROL_BRIDGE", "stale");
                Environment.SetEnvironmentVariable("IISDARK_VISUAL_TRIGGER", "stale");

                ProcessStartInfo info = ProcessStartInfoFactory.Create(
                    @"C:\Windows\System32\inetsrv\InetMgr.exe",
                    @"C:\Windows\System32\inetsrv",
                    false,
                    "IisDark.Hook, Version=0.1.0.0, Culture=neutral, PublicKeyToken=abc",
                    "run");

                Assert.IsFalse(info.UseShellExecute);
                Assert.IsFalse(info.EnvironmentVariables.ContainsKey("APPDOMAIN_MANAGER_ASM"));
                Assert.IsFalse(info.EnvironmentVariables.ContainsKey("APPDOMAIN_MANAGER_TYPE"));
                Assert.IsFalse(info.EnvironmentVariables.ContainsKey("IISDARK_RUN_ID"));
                Assert.IsFalse(info.EnvironmentVariables.ContainsKey("IISDARK_CONTROL_BRIDGE"));
                Assert.IsFalse(info.EnvironmentVariables.ContainsKey("IISDARK_VISUAL_TRIGGER"));
                Assert.AreEqual(@"C:\Windows\System32\inetsrv", info.WorkingDirectory);
            }
            finally
            {
                Environment.SetEnvironmentVariable("APPDOMAIN_MANAGER_ASM", previousAssembly);
                Environment.SetEnvironmentVariable("APPDOMAIN_MANAGER_TYPE", previousType);
                Environment.SetEnvironmentVariable("IISDARK_RUN_ID", previousRunId);
                Environment.SetEnvironmentVariable("IISDARK_CONTROL_BRIDGE", previousBridge);
                Environment.SetEnvironmentVariable("IISDARK_VISUAL_TRIGGER", previousTrigger);
            }
        }

        public static void Create_SetsExactHookEnvironmentWhenThemeIsOn()
        {
            ProcessStartInfo info = ProcessStartInfoFactory.Create(
                @"C:\Windows\System32\inetsrv\InetMgr.exe",
                @"C:\Windows\System32\inetsrv",
                true,
                "IisDark.Hook, Version=0.1.0.0, Culture=neutral, PublicKeyToken=abc",
                "run-123");

            Assert.IsFalse(info.UseShellExecute);
            Assert.AreEqual(
                "IisDark.Hook, Version=0.1.0.0, Culture=neutral, PublicKeyToken=abc",
                info.EnvironmentVariables["APPDOMAIN_MANAGER_ASM"]);
            Assert.AreEqual(
                "IisDark.Hook.IisDarkDomainManager",
                info.EnvironmentVariables["APPDOMAIN_MANAGER_TYPE"]);
            Assert.AreEqual("run-123", info.EnvironmentVariables["IISDARK_RUN_ID"]);
            Assert.AreEqual("visual", info.EnvironmentVariables["IISDARK_CONTROL_BRIDGE"]);
            Assert.AreEqual("combined", info.EnvironmentVariables["IISDARK_VISUAL_TRIGGER"]);
        }
    }
}
