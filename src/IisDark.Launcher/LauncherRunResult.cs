namespace IisDark.Launcher
{
    internal sealed class LauncherRunResult
    {
        internal int ExitCode { get; set; }

        internal bool Started { get; set; }

        internal bool ThemeRequested { get; set; }

        internal bool ThemeEnabled { get; set; }

        internal int? TargetProcessId { get; set; }

        internal string ActualPath { get; set; }

        internal string Reason { get; set; }

        internal string RunId { get; set; }

        internal string Message { get; set; }
    }
}
