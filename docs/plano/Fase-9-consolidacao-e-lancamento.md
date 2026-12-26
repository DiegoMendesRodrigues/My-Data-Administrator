# Fase 9: consolidação e lançamento (Sprints 63 a 70)

**Estado:** plano proposto em 22/12/2026, depois do encerramento da Fase 8. Nenhuma sprint começou. As sprints foram renumeradas em 25/12/2026, porque 58 a 62 foram usadas na Fase 10, e o banco local cifrado (ADR-MDA-053) entrou como Sprint 63, antes da versão candidata. Também em 25/12/2026, o responsável decidiu executar esta fase depois da [Fase 11](Fase-11-ferramentas-de-dados.md), que entra na versão candidata.

**Numeração:** esta é a Fase 9 do repositório e corresponde à fase 10 do roadmap da EFT §25 ("Consolidação e lançamento: compatibilidade, segurança, acessibilidade, documentação, instaladores e processo de releases"). É a última fase do roadmap.

**Requisitos:** EFT §11, §25, §28 e §29; RNF-MDA-001, 012, 013, 014 e 015; EAS §18; ADR-MDA-002, ADR-MDA-007 e ADR-MDA-053 (aprovados).

## Ponto de partida

- Há um executável (`MyDataAdministrator`) e um host auxiliar (`MyDataAdministrator.ConnectorHost`); versão `0.1.0` no projeto Desktop.
- O CI faz restore travado, formato, build e testes em Windows e Ubuntu; `dependencies.yml` verifica vulnerabilidades. **Não há pipeline de release, SBOM, pacote, instalador nem assinatura.**
- O ADR-MDA-007 já decide: publicação autocontida x86-64 sem trimming, host na mesma pasta com hash conferido, Inno Setup e ZIP no Windows, `nfpm` (DEB, RPM), tarball e AppImage no Linux, SHA-256, atestação, SignPath Foundation, atualização só por aviso opcional.
- Os aceites manuais das Fases 3, 4, 6, 7, 8 e 11 não foram feitos; o da Fase 10 é parcial. O da Fase 5 foi concluído.

## Sprints

| Sprint | Entrega | Pronto quando | Depende de |
|---|---|---|---|
| 63 | **Banco local cifrado** (ADR-MDA-053). Primeiro a PoC exigida pelo ADR (compatibilidade do SQLite3 Multiple Ciphers, contrato do conector SQLite, migração interrompida, Windows e Linux com e sem cofre); depois a chave no cofre, a migração do banco atual, os backups cifrados, a cópia da pasta de dados (ADR-MDA-055) e o aviso quando não há cofre | A PoC passa; o banco existente é migrado sem perda e não sobram cópias em claro; sem cofre o aplicativo abre e avisa; `THIRD-PARTY-NOTICES.md` atualizado. Se a PoC falhar, a decisão volta ao responsável | 57 |
| 64 | **Publicação e identidade da versão.** Versão única (SemVer) em `Directory.Build.props`, mostrada em "Sobre"; scripts em `eng/release/` que publicam `win-x64` e `linux-x64` autocontidos, com o host na mesma pasta e o manifesto de hashes; SBOM CycloneDX; checksums SHA-256 | A publicação roda no Windows e no Linux; o aplicativo publicado abre; teste falha se o host divergir do manifesto | 63 |
| 65 | **Windows.** Script Inno Setup (instalação por usuário ou máquina, desinstalação que preserva os dados por padrão) e ZIP portátil | O instalador é gerado no CI e instala, atualiza e desinstala num runner limpo | 64 |
| 66 | **Linux.** Descritor `nfpm` (DEB e RPM, com `libsecret-tools` e bibliotecas gráficas como dependências), tarball, AppImage, `.desktop` e ícones | Pacotes gerados no CI e instalados em contêineres Debian, Ubuntu e Fedora | 64 |
| 67 | **Pipeline de release.** Workflow por tag SemVer com permissões mínimas e ações fixadas por SHA: build, testes, vulnerabilidades, pacotes, SBOM, checksums, atestação, rascunho de release; passo de assinatura desligado até haver certificado; script de verificação | O workflow roda por acionamento manual sem publicar nada; o script confere checksum e atestação | 65, 66 |
| 68 | **Aviso de atualização** (ADR-007, opção E1): desligado por padrão, consulta só os metadados da última release, avisa e abre a página; nada é baixado nem instalado | Testes com servidor falso; sem ligar, nenhuma requisição | 64 |
| 69 | **Endurecimento e compatibilidade.** Revisão de segurança e de licenças (inclui a Oracle FUTC e os avisos de cada pacote), matriz de versões dos SGBDs e drivers (ADR-MDA-054, a redigir), conferência de traduções e de acessibilidade que um teste alcança | Achados corrigidos ou registrados com dono; matriz publicada em `docs/connectors/` | 57 |
| 70 | **Documentação e encerramento.** Guia de instalação por sistema, manual do usuário, diagramas de arquitetura, notas de versão `1.0.0-rc.1`, `SECURITY.md`, `docs/plano/Fase-9-aceite.md`, `CLAUDE.md` | A lista da EFT §29 está completa | 65 a 69 |

Podem correr em paralelo: 65 e 66; 68 e 69.

## Decisões de desenho

1. **Nenhuma sprint publica nada.** Criar tag, publicar release, cadastrar o projeto no SignPath, comprar certificado ou enviar pacote a repositórios é ato do responsável.
2. **Primeira versão é candidata** (`1.0.0-rc.1`). `1.0.0` depende dos aceites manuais.
3. **Sem assinatura até haver certificado**: a release sai com checksums, SBOM e atestação, e a documentação avisa sobre o SmartScreen.
4. **Sem componente proprietário** no pacote (ADR-MDA-002).
5. Ferramentas de build (CycloneDX, Inno Setup, `nfpm`, AppImage) entram fixadas por versão e hash, fora do produto.

## Decisões de 22/12/2026

- A assinatura do host auxiliar entra com o SignPath na Sprint 67; o instalador leva os termos do SNI (Sprint 65).
- O banco local cifrado foi aprovado (ADR-MDA-053). Em 25/12/2026 o responsável pelo produto decidiu que ele entra antes da versão candidata (Sprint 63).
- CodeQL e varredura de segredos já rodam no CI.

## O que depende de uma pessoa

- Instalar em máquina limpa (Windows 11 e as distribuições da EFT) e conferir o cofre.
- Aceites manuais das Fases 3, 4, 6, 7, 8, 10 e 11: IME, leitores de tela, escalas, X11 e Wayland, servidores e provedores de IA reais.
- Cadastro no SignPath e chave GPG dos pacotes Linux.
- Db2 contra um servidor real.

## Fora do escopo

Atualização automática, MSIX, arm64, macOS, telemetria, lojas e repositórios de distribuição, Informix (reservado, ADR-MDA-041), parser e LSP por dialeto (ADR-MDA-008 continua pendente), Data Quality e Modeling Assistant.

## Riscos

1. **Pacote que não abre em máquina limpa** (biblioteca nativa ou dependência gráfica ausente): instalar em contêineres no CI e testar à mão.
2. **Segredos no pipeline:** nenhuma chave no repositório; o workflow de release tem permissões mínimas e só roda por tag ou manualmente.
3. **Tamanho do instalador** com os SDKs de nuvem: medir na Sprint 64.
4. **Aceite manual pendente** pode revelar defeitos que mudem o que já foi feito: por isso a versão é candidata.
