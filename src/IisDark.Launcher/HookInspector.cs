using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace IisDark.Launcher
{
    internal static class HookInspector
    {
        internal static bool TryRead(
            string path,
            Version expectedVersion,
            out HookAssemblyMetadata metadata,
            out string error)
        {
            metadata = null;
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    error = "Hook não encontrado em " + (path ?? "<caminho nulo>") + ".";
                    return false;
                }

                AssemblyName name = AssemblyName.GetAssemblyName(path);
                if (!string.Equals(name.Name, HookContract.AssemblySimpleName, StringComparison.Ordinal))
                {
                    error = "Nome simples do Hook inesperado: " + name.Name;
                    return false;
                }

                if (expectedVersion == null || name.Version == null || name.Version != expectedVersion)
                {
                    error = "Versão do Hook incompatível: "
                        + (name.Version == null ? "<nula>" : name.Version.ToString())
                        + " (esperada " + (expectedVersion == null ? "<nula>" : expectedVersion.ToString()) + ").";
                    return false;
                }

                byte[] publicKeyToken = name.GetPublicKeyToken();
                if (publicKeyToken == null || publicKeyToken.Length == 0)
                {
                    error = "O Hook não possui nome forte.";
                    return false;
                }

                string peError;
                if (!PeInspector.IsAmd64(path, out peError))
                {
                    error = "O Hook não é um assembly x64 válido: " + peError;
                    return false;
                }

                metadata = new HookAssemblyMetadata
                {
                    FilePath = Path.GetFullPath(path),
                    FullName = name.FullName,
                    TypeName = HookContract.ManagerTypeName,
                    Version = name.Version,
                    PublicKeyToken = ToHex(publicKeyToken)
                };
                return true;
            }
            catch (Exception exception)
            {
                error = "Falha ao inspecionar o Hook: " + exception.Message;
                return false;
            }
        }

        private static string ToHex(byte[] bytes)
        {
            StringBuilder builder = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes)
            {
                builder.Append(value.ToString("x2"));
            }

            return builder.ToString();
        }
    }
}
