using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class CommandLineOptionsTests
    {
        public static void Default_RequestsTheme()
        {
            CommandLineOptions options = CommandLineOptions.Parse(null);
            Assert.IsTrue(options.ThemeRequested);
            Assert.IsFalse(options.ShowHelp);
            Assert.IsNull(options.Error);
        }

        public static void NoTheme_DisablesTheme()
        {
            CommandLineOptions options = CommandLineOptions.Parse(new[] { "--no-theme" });
            Assert.IsFalse(options.ThemeRequested);
            Assert.IsNull(options.Error);
        }

        public static void Help_IgnoresOtherArguments()
        {
            CommandLineOptions options = CommandLineOptions.Parse(new[] { "--help", "--unknown" });
            Assert.IsTrue(options.ShowHelp);
            Assert.IsNull(options.Error);
        }

        public static void Unknown_ReturnsError()
        {
            CommandLineOptions options = CommandLineOptions.Parse(new[] { "--theme" });
            Assert.IsNotNull(options.Error);
            Assert.IsTrue(options.Error.Contains("--theme"));
        }
    }
}
