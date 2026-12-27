# 0001 — Carregar o Hook por AppDomainManager a partir do GAC

**Status:** aceito em 2026-12-24 para a Fase 0.1.

O `InetMgr.exe` é um host nativo x64 que importa funções de hospedagem do CLR (`CorBindToRuntimeEx` e `ClrCreateManagedInstance`); ele não é um executável gerenciado. A chamada exata em tempo de execução não foi instrumentada nesta fase. Decidimos carregar o `IisDark.Hook` como `AppDomainManager` por `APPDOMAIN_MANAGER_ASM`/`APPDOMAIN_MANAGER_TYPE` definidos apenas no processo filho pelo Launcher, com o assembly de nome forte instalado no GAC. Antes de definir as variáveis, o Launcher valida o PE x64 do alvo, valida o runtime .NET Framework 4.8 e faz um preflight de resolução do Hook em um `AppDomain` separado, aceitando somente localização no GAC ou no diretório do alvo; se o preflight falhar, inicia o IIS sem tema.

**Por que:** o experimento em host nativo e depois no próprio IIS confirmou que as variáveis são honradas nesse caminho e que `InitializeNewDomain` executa em todos os AppDomains. Um assembly ausente ou inválido impede o processo de abrir (por exemplo, `TypeLoadException`/`FileLoadException` no `Start()`), por isso o preflight e o fallback são obrigatórios. A alternativa de alterar `InetMgr.exe.config` ou arquivos em `inetsrv` fica fora do escopo, e uma extensão oficial do IIS não foi escolhida porque não oferece, por si só, tema global.

**Consequências:** o Launcher é elevado desde o início; a distribuição do Hook passa pelo GAC; a identidade de nome forte faz parte do endereço carregado e precisa coincidir entre build e instalação; a arquitetura suportada nesta fase é x64. A prova cobre carregamento e diagnóstico; o tema e os hooks de UI dependem das fases seguintes. A instalação suportada por MSI será definida na Fase 5.
