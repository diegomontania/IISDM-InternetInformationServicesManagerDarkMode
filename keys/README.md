# Chave de nome forte local

O build assinado de `IisDark.Hook` usa `keys/IisDark.snk`. Essa chave é uma identidade de desenvolvimento e **não é versionada** (`*.snk` está no `.gitignore`).

Execute `./build.ps1`: se a chave não existir, o script gera uma chave RSA de 2048 bits no formato SNK antes de compilar. Cada máquina pode ter uma identidade local diferente; ao trocar a chave, remova a versão antiga do GAC antes de instalar a nova.

Uma chave de release e o mecanismo de instalação suportado (MSI) serão definidos na Fase 5. Não reutilize esta chave de desenvolvimento em releases públicas.
