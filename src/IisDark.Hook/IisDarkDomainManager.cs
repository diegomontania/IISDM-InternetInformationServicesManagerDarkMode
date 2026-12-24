using System;

namespace IisDark.Hook
{
    // Fase 0.1: esqueleto. O diagnóstico e o carregamento são implementados na próxima fatia.
    public sealed class IisDarkDomainManager : AppDomainManager
    {
        public override void InitializeNewDomain(AppDomainSetup appDomainInfo)
        {
            base.InitializeNewDomain(appDomainInfo);
        }
    }
}
