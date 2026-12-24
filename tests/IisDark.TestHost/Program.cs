using System;
using System.IO;
using System.Text;
using System.Threading;

namespace IisDark.TestHost
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                bool createSecondDomain = Array.IndexOf(args, "--second-domain") >= 0;
                string reportPath = Environment.GetEnvironmentVariable("IISDARK_TESTHOST_REPORT");

                if (createSecondDomain)
                {
                    AppDomain secondDomain = AppDomain.CreateDomain("IisDark.Tests.SecondDomain");
                    AppDomain.Unload(secondDomain);
                }

                if (!string.IsNullOrEmpty(reportPath))
                {
                    StringBuilder report = new StringBuilder();
                    report.AppendLine("pid=" + GetCurrentProcessId());
                    report.AppendLine("envAsmAfterClr=" + (Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_ASM") != null));
                    report.AppendLine("envTypeAfterClr=" + (Environment.GetEnvironmentVariable("APPDOMAIN_MANAGER_TYPE") != null));
                    report.AppendLine("runId=" + (Environment.GetEnvironmentVariable("IISDARK_RUN_ID") ?? string.Empty));
                    report.AppendLine("secondDomainCreated=" + createSecondDomain);

                    string temporaryPath = reportPath + ".tmp";
                    File.WriteAllText(temporaryPath, report.ToString(), new UTF8Encoding(false));
                    if (File.Exists(reportPath))
                    {
                        File.Delete(reportPath);
                    }

                    File.Move(temporaryPath, reportPath);
                }

                int holdMilliseconds;
                if (int.TryParse(Environment.GetEnvironmentVariable("IISDARK_TESTHOST_HOLD_MS"), out holdMilliseconds)
                    && holdMilliseconds > 0)
                {
                    Thread.Sleep(Math.Min(holdMilliseconds, 10000));
                }

                return 0;
            }
            catch (Exception exception)
            {
                try
                {
                    Console.Error.WriteLine(exception);
                }
                catch
                {
                    // O host de teste não pode falhar ao relatar.
                }

                return 1;
            }
        }

        private static int GetCurrentProcessId()
        {
            return System.Diagnostics.Process.GetCurrentProcess().Id;
        }
    }
}
