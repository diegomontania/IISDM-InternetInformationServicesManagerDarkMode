using System;
using System.IO;
using System.Reflection;
using IisDark.Launcher;

namespace IisDark.Tests
{
    internal static class HookInspectorTests
    {
        public static void TryRead_AcceptsBuiltStrongNamedHook()
        {
            HookAssemblyMetadata metadata;
            string error;
            Version expectedVersion = typeof(CommandLineOptions).Assembly.GetName().Version;
            Assert.IsTrue(
                HookInspector.TryRead(TestPaths.HookAssembly, expectedVersion, out metadata, out error),
                error);
            Assert.IsNotNull(metadata);
            Assert.AreEqual(AssemblyName.GetAssemblyName(TestPaths.HookAssembly).FullName, metadata.FullName);
            Assert.IsTrue(metadata.PublicKeyToken.Length > 0);
            Assert.AreEqual("IisDark.Hook.IisDarkDomainManager", metadata.TypeName);
            Assert.IsNull(error);
        }

        public static void TryRead_RejectsMissingWrongVersionAndWrongName()
        {
            HookAssemblyMetadata metadata;
            string error;
            Version expectedVersion = typeof(CommandLineOptions).Assembly.GetName().Version;

            Assert.IsFalse(
                HookInspector.TryRead(
                    Path.Combine(TestPaths.CreateTemporaryDirectory(), "IisDark.Hook.dll"),
                    expectedVersion,
                    out metadata,
                    out error));
            Assert.IsTrue(error.Contains("não encontrado"), error);

            Assert.IsFalse(
                HookInspector.TryRead(TestPaths.HookAssembly, new Version(9, 9, 9, 9), out metadata, out error));
            Assert.IsTrue(error.Contains("Versão"), error);

            Assert.IsFalse(
                HookInspector.TryRead(typeof(HookInspectorTests).Assembly.Location, expectedVersion, out metadata, out error));
            Assert.IsTrue(error.Contains("Nome simples"), error);
        }
    }
}
