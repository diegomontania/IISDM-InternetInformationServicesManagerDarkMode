using System;

namespace IisDark.Launcher
{
    internal sealed class HookAssemblyMetadata
    {
        internal string FilePath { get; set; }

        internal string FullName { get; set; }

        internal string TypeName { get; set; }

        internal Version Version { get; set; }

        internal string PublicKeyToken { get; set; }
    }
}
