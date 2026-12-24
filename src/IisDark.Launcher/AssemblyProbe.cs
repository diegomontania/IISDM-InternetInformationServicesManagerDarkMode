using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace IisDark.Launcher
{
    [Serializable]
    public sealed class AssemblyProbeResult
    {
        public bool Success { get; set; }

        public bool TypeFound { get; set; }

        public bool DerivesFromAppDomainManager { get; set; }

        public bool HasPublicParameterlessConstructor { get; set; }

        public string AssemblyFullName { get; set; }

        public string Location { get; set; }

        public string ErrorType { get; set; }

        public string ErrorMessage { get; set; }
    }

    public sealed class AssemblyProbe : MarshalByRefObject
    {
        public AssemblyProbeResult Probe(string assemblyFullName, string typeName)
        {
            try
            {
                Assembly assembly = Assembly.Load(assemblyFullName);
                Type type = assembly.GetType(typeName, false, false);
                return new AssemblyProbeResult
                {
                    Success = true,
                    TypeFound = type != null,
                    DerivesFromAppDomainManager = type != null && typeof(AppDomainManager).IsAssignableFrom(type),
                    HasPublicParameterlessConstructor = type != null && type.GetConstructor(Type.EmptyTypes) != null,
                    AssemblyFullName = assembly.FullName,
                    Location = SafeLocation(assembly)
                };
            }
            catch (Exception exception)
            {
                return new AssemblyProbeResult
                {
                    Success = false,
                    ErrorType = exception.GetType().FullName,
                    ErrorMessage = exception.Message
                };
            }
        }

        private static string SafeLocation(Assembly assembly)
        {
            try
            {
                return assembly.Location ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    internal static class AssemblyProbeRuntime
    {
        internal static bool TryProbe(
            string assemblyFullName,
            string typeName,
            string applicationBase,
            out AssemblyProbeResult result,
            out string error)
        {
            result = null;
            error = null;
            AppDomain probeDomain = null;
            try
            {
                if (string.IsNullOrEmpty(applicationBase) || !Directory.Exists(applicationBase))
                {
                    error = "O diretório de aplicação do alvo não existe: " + (applicationBase ?? "<nulo>");
                    return false;
                }

                AppDomainSetup setup = new AppDomainSetup
                {
                    ApplicationBase = Path.GetFullPath(applicationBase),
                    PrivateBinPath = null,
                    ConfigurationFile = null
                };

                probeDomain = AppDomain.CreateDomain(
                    "IisDark.HookPreflight." + Guid.NewGuid().ToString("N"),
                    null,
                    setup);

                object instance = probeDomain.CreateInstanceAndUnwrap(
                    typeof(AssemblyProbe).Assembly.FullName,
                    typeof(AssemblyProbe).FullName);
                AssemblyProbe probe = (AssemblyProbe)instance;
                result = probe.Probe(assemblyFullName, typeName);
                return true;
            }
            catch (Exception exception)
            {
                Exception root = exception is TargetInvocationException && exception.InnerException != null
                    ? exception.InnerException
                    : exception;
                error = "Falha ao criar a sondagem de resolução: " + root.GetType().FullName + ": " + root.Message;
                return false;
            }
            finally
            {
                if (probeDomain != null)
                {
                    try
                    {
                        AppDomain.Unload(probeDomain);
                    }
                    catch (Exception unloadException)
                    {
                        if (error == null)
                        {
                            error = "Falha ao descarregar o domínio de sondagem: " + unloadException.Message;
                        }
                    }
                }
            }
        }
    }
}
