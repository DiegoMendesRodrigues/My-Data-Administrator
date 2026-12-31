# ADR-MDA-007 — Empacotamento, assinatura e atualização por plataforma

| Campo | Valor |
|---|---|
| Status | **Aprovado** em 2026-12-21 pela escolha recomendada neste ADR (o responsável delegou as aprovações pendentes à sugestão); a **contratação** do serviço de assinatura continua ação do responsável |
| Data | 2026-12-21 |
| Requisitos | EFT §11 e §11.1, RNF-MDA-001, RNF-MDA-013, RNF-MDA-014; EAS §18 |
| Substitui | — |

## Contexto

A EFT §11 prevê instalador EXE (MSIX como opção) no Windows 11, DEB para Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS e Zorin OS, RPM para Fedora, e AppImage e tarball como formatos complementares, em x86-64. A §11.1 exige instalação e desinstalação documentadas, atualizações opcionais e verificadas, assinatura de executáveis e artefatos quando viável, checksums, notas de versão, testes em máquinas limpas e documentação de dependências nativas. A EAS §18.3 lista o pipeline de release: restore travado, build Release, testes, análise e verificação de vulnerabilidades, SBOM, empacotamento por plataforma, checksums, assinatura e publicação.

Fatos do estado atual:

- Há um executável: `MyDataAdministrator` (Desktop). O CI já faz restore travado, formato, build e testes em Windows e Ubuntu, e o workflow `dependencies.yml` (ADR-MDA-002) verifica vulnerabilidades. **Não existe pipeline de release, SBOM, empacotamento nem assinatura.**
- O ADR-MDA-004 (aprovado, condicionado à PoC) acrescenta um **segundo executável**, o host auxiliar de conectores nativos (`MyDataAdministrator.ConnectorHost`). A POC-02 mostrou que o host sobe em cerca de 100 ms e que o canal local precisa de buffer explícito e sem `Flush` no Windows.
- O ADR-MDA-002 (aprovado) diz que o instalador **não** leva componentes nativos proprietários (Db2 `clidriver`, SDK do Informix); leva os drivers gerenciados e o DuckDB nativo.
- O Linux depende de `secret-tool`/libsecret (ADR-MDA-003) e de bibliotecas gráficas e de WebView a validar por distribuição (EAS §18.2).
- Os dados locais ficam fora da pasta do programa (`%LOCALAPPDATA%` ou `~/.local/share`), e o aplicativo faz backup `.bak` antes de migrar o banco local (RNF-MDA-013).

## Opções consideradas

**A. Formato no Windows**
1. **Instalador EXE (Inno Setup) mais ZIP portátil.** Prós: instalador simples, por usuário ou por máquina, sem exigir a Microsoft Store; funciona com o host auxiliar ao lado do executável; Inno Setup é gratuito e de licença permissiva. Contras: assinatura própria (Authenticode) e SmartScreen constrói reputação aos poucos.
2. **MSIX.** Prós: instalação e atualização limpas, desinstalação íntegra. Contras: exige certificado confiável, sandbox e virtualização de arquivos e de registro podem atrapalhar o cofre (Credential Manager), o host auxiliar e arquivos do usuário; o ADR-MDA-003 e a POC não o validaram.

**B. Formato no Linux**
1. **DEB e RPM gerados por `nfpm` (MIT), mais tarball e AppImage.** Prós: um descritor para os dois formatos; as dependências nativas entram como dependências do pacote (`libsecret-tools`, bibliotecas gráficas). Contras: um pacote por família e testes por distribuição.
2. **Só AppImage.** Prós: um artefato. Contras: integração desktop e Secret Service pior, e a EFT pede DEB e RPM.

**C. Montagem do pacote**
1. **`dotnet publish` autocontido (self-contained), `win-x64` e `linux-x64`, sem trimming** (Avalonia, EF Core e o registro de conectores usam reflexão), com o host auxiliar publicado **na mesma pasta de saída** para compartilhar o runtime e não duplicar dezenas de MiB.
2. **Dependente do framework.** Instalador menor, mas exige o runtime .NET 10 na máquina e contraria "ambientes sem dependências de desenvolvimento".

**D. Assinatura (a escolha da fonte do certificado é do responsável)**
1. **SignPath Foundation** (assinatura gratuita para projetos de código aberto, com certificado em HSM e política de build).
2. **Azure Trusted Signing** (serviço pago e baseado em assinatura da conta).
3. **Certificado OV ou EV comprado** de uma autoridade.
4. **Sem assinatura de código no início**, só checksums e atestação de procedência; o Windows mostra aviso do SmartScreen.

**E. Atualização**
1. **Verificação opcional com aviso**: consulta a página de releases, avisa e abre o download; nada é instalado sozinho.
2. **Atualização automática** com download, verificação e substituição.
3. **Só manual**, sem nenhuma consulta de rede.

## Decisão proposta

1. **Windows:** instalador EXE (Inno Setup) e ZIP portátil; MSIX fica fora da primeira versão e só entra por novo ADR depois de validar cofre, host auxiliar e arquivos do usuário.
2. **Linux:** DEB e RPM por `nfpm`, tarball e AppImage como complementares; dependências nativas declaradas como dependências do pacote e listadas na documentação.
3. **Publicação:** autocontido, x86-64 (arm64 e macOS fora de escopo, EFT §11.1), sem trimming, ReadyToRun opcional se a medição de partida justificar. **O host auxiliar sai na mesma pasta** que o executável principal.
4. **Host auxiliar:** só o executável da instalação é aceito. O aplicativo o inicia por caminho fixo ao lado do seu próprio executável, **sem shell**, e confere o hash dele contra o manifesto de hashes gravado no build antes de iniciar (o host carrega código nativo de um caminho informado pelo usuário, então a integridade do próprio host importa). O instalador e o `nfpm` instalam os dois executáveis juntos; desinstalar remove os dois.
5. **Pipeline de release** (workflow disparado por tag SemVer, com permissões mínimas): restore travado, build Release, testes, verificação de vulnerabilidades (ADR-MDA-002), **SBOM CycloneDX**, publicação por plataforma, empacotamento, **checksums SHA-256**, **atestação de procedência** do GitHub para os artefatos, assinatura e publicação com notas de versão e matriz de compatibilidade. Ações do GitHub fixadas por SHA, como hoje.
6. **Assinatura:** Authenticode para o executável, o host, as DLLs próprias e o instalador no Windows; assinatura GPG dos checksums e dos pacotes no Linux. Recomenda-se a **opção D1 (SignPath Foundation)**, por ser gratuita para código aberto. **Esta escolha e qualquer gasto são do responsável**; enquanto não houver certificado, a primeira versão sai com checksums, SBOM e atestação e documenta o aviso do SmartScreen.
7. **Atualização:** opção E1 na primeira versão (consulta opcional, desligada até o usuário ligar, sem telemetria, sem envio de dados do usuário; baixa só o arquivo de metadados). A instalação do novo pacote é manual e **verifica assinatura e checksum**. Atualização automática fica para um ADR futuro. Os drivers só mudam com uma nova versão do aplicativo (ADR-MDA-002).
8. **Dados do usuário:** atualizar e desinstalar **não** apagam `%LOCALAPPDATA%\MyDataAdministrator` nem `~/.local/share/MyDataAdministrator`; o backup antes da migração do banco local continua (RNF-MDA-013). A desinstalação oferece apagar os dados, desmarcada por padrão. Segredos no cofre do sistema não são tocados.
9. **Segredos no pipeline:** chaves de assinatura nunca no repositório; só no serviço de assinatura ou em segredos do ambiente de release, nunca em logs.

## Consequências

- Positivas: um pipeline que cumpre a EFT §11.1 e a EAS §18.3; o host auxiliar entra no mesmo instalador, com integridade conferida; sem componente proprietário no instalador; SBOM e atestação desde a primeira versão.
- Negativas: manter Inno Setup, `nfpm` e a automação; testar instalação em máquina limpa em cada distribuição; sem certificado, o SmartScreen avisa; sem atualização automática, o usuário atualiza à mão.
- Segurança: a verificação de hash do host reduz a chance de um executável trocado receber a senha; o manifesto de hashes é assinado junto do pacote. Um atacante com escrita na pasta de instalação já controla o aplicativo, então o hash protege contra troca acidental ou parcial, não contra isso.
- Impacto no plano: o pipeline de release é trabalho próprio (não está em nenhuma fase); deve ser dimensionado antes da primeira versão pública.

## Validação

- Instalar, atualizar e desinstalar em máquina limpa: Windows 11 (Sandbox ou VM) e as distribuições da EFT (contêineres ou VMs), conferindo os dois executáveis, o cofre e os dados preservados.
- Verificar assinatura, checksum e atestação do pacote publicado por um script do próprio repositório, em CI.
- Teste que falha se o manifesto de hashes não bater com o host ou se o host sair da pasta do executável principal.
- Medir o tamanho do pacote e o tempo de partida; revisar o ADR se o instalador passar de um limite acordado.

## Decisões (2026-12-21)

Aprovadas as recomendações: Inno Setup e ZIP no Windows, MSIX fora da primeira versão, `nfpm` no Linux, publicação autocontida com o host ao lado e hash conferido, SBOM, checksums e atestação, atualização só por aviso opcional e **SignPath Foundation** como origem da assinatura. Cadastrar o projeto no SignPath (ou outro serviço) exige conta e termos em nome do responsável e **não foi feito**: até lá as versões saem sem assinatura de código, com checksums, SBOM e atestação, e o SmartScreen avisa.

## Complemento de 31/12/2026: o que a Fase 9 implementou

- O host auxiliar fica na subpasta `connector-host/`, como o aplicativo espera, autocontido e com o manifesto calculado sobre a saída publicada.
- A release por tag publica direto (não como rascunho), a pedido do responsável, na versão 0.9.0.
- Não há passo de assinatura no pipeline: ele entra quando houver certificado.
- Ferramentas fixadas por versão e hash: Inno Setup 7.1.1, nfpm 2.49.2, appimagetool 1.9.1, runtime AppImage 20251108 e CycloneDX 6.1.1.

## Complemento (31/12/2026): a versão atual vem do website

A pedido do responsável pelo produto, o aviso de versão nova (opção E1) deixa de consultar as releases do GitHub e lê `https://mydataadministrator.aplicativoia.online/version.php` (JSON, chave `version`). Continua anônimo, sem redirecionamento, com resposta limitada a 64 KiB e a consulta automática desligada por padrão. Versão igual à do aplicativo mostra a janela "Atualizado"; **qualquer versão diferente** mostra "Nova versão", com o botão que abre o website (endereço fixo no aplicativo, nunca lido da resposta).

## Complemento (31/12/2026): MSIX para a Microsoft Store

A pedido do responsável pelo produto, o aplicativo vai para a Microsoft Store como **MSIX** (produto `9P3MJMSP6B92`), o que substitui a decisão de deixar o MSIX fora da primeira versão. Motivo: a Store assina o MSIX, e o envio de EXE exigiria um certificado Authenticode que o projeto não tem. Os instaladores da release do GitHub não mudam.

- `eng/packaging/windows/msix.ps1` e `AppxManifest.xml`; identidade do Partner Center; só x64 e Windows 11; capacidade `runFullTrust`.
- A versão do pacote não pode começar em 0 na Store; o parâmetro `-PackageVersion` a separa da versão do aplicativo.
- **Diferença de comportamento:** em um pacote MSIX o Windows redireciona as gravações em `%LOCALAPPDATA%` para a área do pacote, e desinstalar o aplicativo da Store **apaga** o banco local. No instalador EXE os dados são preservados.
- O pacote não foi instalado em nenhuma máquina antes do envio (exigiria modo de desenvolvedor ou um certificado de teste): a certificação da Store é o primeiro teste.
