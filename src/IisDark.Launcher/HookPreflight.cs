using System;
using System.IO;

namespace IisDark.Launcher
{
    internal sealed class HookAvailability
    {
        internal bool IsAvailable { get; set; }

        internal string Reason { get; set; }

        internal HookAssemblyMetadata Hook { get; set; }

        internal string ResolvedLocation { get; set; }

    }

    internal static class HookPreflight
    {
        internal static HookAvailability Check(
            string hookPath,
            Version expectedVersion,
            string applicationBase,
            string[] allowedResolutionRoots)
        {
            HookAvailability availability = new HookAvailability
            {
                IsAvailable = false
            };

            HookAssemblyMetadata metadata;
            string identityError;
            if (!HookInspector.TryRead(hookPath, expectedVersion, out metadata, out identityError))
            {
                availability.Reason = identityError;
                return availability;
            }

            availability.Hook = metadata;

            AssemblyProbeResult result;
            string probeError;
            if (!AssemblyProbeRuntime.TryProbe(
                metadata.FullName,
                metadata.TypeName,
                applicationBase,
                out result,
                out probeError))
            {
                availability.Reason = probeError;
                return availability;
            }

            if (result == null || !result.Success)
            {
                availability.Reason = result == null
                    ? "A sondagem não retornou resultado."
                    : "O CLR não resolveu o Hook no contexto do alvo: "
                        + (result.ErrorType ?? "erro") + ": " + (result.ErrorMessage ?? "sem mensagem");
                return availability;
            }

            if (!result.TypeFound)
            {
                availability.Reason = "O tipo " + metadata.TypeName + " não existe no assembly carregado.";
                return availability;
            }

            if (!result.DerivesFromAppDomainManager)
            {
                availability.Reason = "O tipo " + metadata.TypeName + " não deriva de AppDomainManager.";
                return availability;
            }

            if (!result.HasPublicParameterlessConstructor)
            {
                availability.Reason = "O tipo " + metadata.TypeName + " não possui construtor público sem parâmetros.";
                return availability;
            }

            if (!string.Equals(result.AssemblyFullName, metadata.FullName, StringComparison.Ordinal))
            {
                availability.Reason = "Identidade carregada diferente da identidade inspecionada.";
                return availability;
            }

            if (!IsLocationAllowed(result.Location, allowedResolutionRoots))
            {
                availability.Reason = "O Hook foi resolvido fora dos locais permitidos: "
                    + (string.IsNullOrEmpty(result.Location) ? "<localização vazia>" : result.Location);
                return availability;
            }

            availability.IsAvailable = true;
            availability.ResolvedLocation = result.Location;
            availability.Reason = null;
            return availability;
        }

        internal static bool IsLocationAllowed(string location, string[] allowedResolutionRoots)
        {
            if (string.IsNullOrEmpty(location) || allowedResolutionRoots == null)
            {
                return false;
            }

            string fullLocation;
            try
            {
                fullLocation = Path.GetFullPath(location);
            }
            catch
            {
                return false;
            }

            foreach (string root in allowedResolutionRoots)
            {
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }

                string fullRoot;
                try
                {
                    fullRoot = Path.GetFullPath(root).TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);
                }
                catch
                {
                    continue;
                }

                if (fullLocation.Equals(fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (fullLocation.StartsWith(
                    fullRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
