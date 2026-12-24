using System;

namespace IisDark.Launcher
{
    internal sealed class HookAvailability
    {
        internal bool IsAvailable { get; set; }

        internal string Reason { get; set; }

        internal HookAssemblyMetadata Hook { get; set; }

        internal string ResolvedLocation { get; set; }

        internal string ApplicationBase { get; set; }
    }

    internal static class HookPreflight
    {
        internal static HookAvailability Check(
            string hookPath,
            Version expectedVersion,
            string applicationBase)
        {
            HookAvailability availability = new HookAvailability
            {
                ApplicationBase = applicationBase,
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

            availability.IsAvailable = true;
            availability.ResolvedLocation = result.Location;
            availability.Reason = null;
            return availability;
        }
    }
}
