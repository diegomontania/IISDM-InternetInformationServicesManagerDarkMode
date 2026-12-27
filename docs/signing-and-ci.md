# CI e assinatura Authenticode

Data: 2026-12-26 (America/Sao_Paulo)

## GitHub Actions

[.github/workflows/ci.yml](../.github/workflows/ci.yml) roda em push na `main`, pull requests e por `workflow_dispatch`.

1. checkout e .NET SDK 11.0.x;
2. instala WiX 5.0.2 em `.tools\wix5`;
3. executa `scripts/build-release.ps1` — compila, roda os **45 testes**, gera MSI, pacote zip, source zip e `SHA256SUMS.txt`;
4. publica `artifacts/release` como artifact `iisdark-ci-<sha>` por 14 dias.

No runner `AppsUseLightTheme=1`. O teste de OpenFileDialog foi adaptado para validar o comportamento correto nos dois temas: com tema de aplicativo escuro exige `meanLuma < 70`; com tema claro exige `meanLuma > 70` (limitação conhecida e aceita). Abertura, captura, classe, título, resultado e shutdown continuam exigidos nos dois casos. A suíte passou 45/45 no CI e 45/45 no host escuro.

As actions usam versões que emitem aviso de depreciação do Node 20 no runner; é só um warning, não uma falha. Atualizar as versões das actions é manutenção recomendada.

## Fluxo de assinatura

`scripts/sign-artifacts.ps1`:

- procura `signtool.exe` no `Windows Kits\10\bin` (x64, maior versão), no App Certification Kit ou via `-SignToolPath`;
- assina com SHA-256 e, por padrão, timestamp RFC 3161 em `http://timestamp.digicert.com` (`/tr`/`/td`), configurável por `-TimestampUrl` ou desligável com `-NoTimestamp`;
- `-Stage Binaries`: assina `IisDark.Hook.dll` e `IisDark.Launcher.exe` depois copia o Hook assinado para `src\IisDark.Launcher\bin\Release\net48\hook\IisDark.Hook.dll` (a cópia usada pelo MSI);
- `-Stage Msi`: assina o MSI em `artifacts\release\<versão>\` (ou `-MsiPath`);
- por padrão verifica que a assinatura existe e tem signer; com `-RequireValidSignature` exige `AuthenticodeSignature.Status == Valid`.

`scripts/build-release.ps1` aceita `-CodeSigningCertificatePath`, `-TimestampUrl`, `-NoTimestamp` e `-RequireValidSignature`. Com certificado, chama a etapa `Binaries` após build/testes e antes do MSI (para os binários instalados ficarem assinados), e a etapa `Msi` depois do MSI e antes de montar pacote/hashes. A senha vem de `IISDARK_CODESIGN_PASSWORD`:

```powershell
$secure = Read-Host 'Senha do PFX' -AsSecureString
$env:IISDARK_CODESIGN_PASSWORD = [Net.NetworkCredential]::new('', $secure).Password
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 `
  -CodeSigningCertificatePath C:\caminho\codesign.pfx -RequireValidSignature
Remove-Item Env:\IISDARK_CODESIGN_PASSWORD
```

`*.pfx` e `*.p12` estão no `.gitignore`. Nunca versione o certificado, a senha ou a chave `.snk`.

## Limitações e próximo passo

- A **0.1.6 é publicada sem Authenticode** porque ainda não há certificado confiável; a próxima release deverá usar o fluxo assinado. A chave de nome forte (`*.snk`) também não é publicada.
- O caminho positivo de `-RequireValidSignature` (certificado realmente confiável) ainda não foi exercitado; só o caminho autoassinado.
- Ainda não há workflow de publicação assinada por tag. O CI atual gera e guarda artefatos sem assinar. Para uma release assinada: obter um certificado de code signing confiável (OV/EV ou Azure Trusted Signing), configurar os segredos do GitHub (por exemplo PFX base64 e senha), adicionar um workflow de release que rode `build-release.ps1` com `-CodeSigningCertificatePath` e `-RequireValidSignature`, verificar o publisher e publicar os novos hashes. O certificado precisa ser fornecido pelo mantenedor; não há como gerar confiança pública localmente.
