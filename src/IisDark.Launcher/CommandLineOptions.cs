using System;

namespace IisDark.Launcher
{
    internal sealed class CommandLineOptions
    {
        private CommandLineOptions()
        {
        }

        internal bool ThemeRequested { get; private set; }

        internal bool ShowHelp { get; private set; }

        internal string Error { get; private set; }

        internal static CommandLineOptions Parse(string[] args)
        {
            CommandLineOptions options = new CommandLineOptions
            {
                ThemeRequested = true
            };

            if (args != null)
            {
                foreach (string argument in args)
                {
                    if (string.Equals(argument, "--no-theme", StringComparison.Ordinal))
                    {
                        options.ThemeRequested = false;
                    }
                    else if (string.Equals(argument, "--help", StringComparison.Ordinal)
                        || string.Equals(argument, "-h", StringComparison.Ordinal))
                    {
                        options.ShowHelp = true;
                    }
                    else if (options.Error == null)
                    {
                        options.Error = "Argumento desconhecido: " + argument;
                    }
                }
            }

            if (options.ShowHelp)
            {
                options.Error = null;
            }

            return options;
        }
    }
}
