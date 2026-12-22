# ADR-MDA-002 — Distribuição e atualização de drivers

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 2026-12-21 |
| Data | 2026-12-21 |
| Requisitos | RNF-MDA-012, RNF-MDA-014, EAS §7.4, §18, §27; EFT §3.4 |
| Substitui | — |

## Contexto

Todo conector encapsula um driver oficial ou maduro (EAS §7.4), e a EAS exige, para cada um, um registro com pacote, versão, fornecedor, licença, dependências transitivas, plataformas, política de atualização, forma de distribuição, CVEs e limitações. A EAS §27 deixa em aberto a "distribuição exata de drivers" e a "política de atualização automática". Este ADR bloqueia o empacotamento dos conectores e, junto com o ADR-MDA-004, a Sprint 42 (Db2 e Informix).

Situação atual (Fases 1 a 6):

- **Drivers gerenciados** (NuGet): Microsoft.Data.Sqlite, Npgsql, Microsoft.Data.SqlClient, MySqlConnector, MongoDB.Driver, StackExchange.Redis, FirebirdSql.Data.FirebirdClient, CassandraCSharpDriver, os SDKs da AWS, `Azure.Identity`, `Google.Apis.Auth`, `Microsoft.Azure.Cosmos` e `Oracle.ManagedDataAccess.Core`. Entram no pacote do aplicativo pelo restore; versões em `Directory.Packages.props`, avisos em `THIRD-PARTY-NOTICES.md`, um ADR por driver.
- **Driver com componente nativo embutido**: DuckDB (`DuckDB.NET.Data.Full`), com a biblioteca nativa por runtime dentro do pacote.
- **Licença não OSI**: Oracle (Oracle Free Use Terms and Conditions, FUTC), já distribuído; pede revisão do responsável (ADR-MDA-032).
- **Candidatos nativos e proprietários, ainda fora do código**: Db2 (`Net.IBM.Data.Db2` mais o `clidriver` da IBM, por sistema e arquitetura) e Informix (SDK nativo). A EFT §2.2 e o plano da Fase 6 tratam o SDK nativo do Informix como fora de escopo.
- Não há carregamento de plugins nem marketplace (EAS §7.5): todo conector é referenciado e compilado no aplicativo.

## Opções consideradas

1. **Tudo embutido, atualização só com o aplicativo.** Todos os drivers vão no instalador; um driver novo ou corrigido sai numa nova versão do aplicativo. Prós: simples, reproduzível, sem superfície de ataque de download, coerente com "sem plugins". Contras: não dá para distribuir componente cuja licença proíbe a redistribuição (IBM); um CVE num driver exige uma nova versão do aplicativo.
2. **Embutir os gerenciados e deixar os nativos proprietários por conta do usuário.** O instalador leva o que a licença permite; para Db2 (e Informix, se um dia entrar) o usuário instala o cliente da IBM por conta própria e informa o caminho (opção do provedor do perfil, ADR-MDA-028), com verificação de versão e mensagem clara se faltar. Prós: respeita licenças, o projeto não redistribui binário proprietário. Contras: atrito de instalação e de suporte, e depende do ADR-MDA-004 para isolar o componente nativo.
3. **Download sob demanda dos drivers por um gerenciador do aplicativo.** Prós: instalador pequeno e atualização independente. Contras: exige um canal de distribuição assinado, verificação de integridade, tratamento de licença por download, e se aproxima de um marketplace, que a EAS exclui. Fora de escopo agora.

## Decisão

**Opção 2** (aprovada), com estas regras:

1. **Embutidos no instalador**: todo driver gerenciado e o DuckDB nativo, cuja licença permite a redistribuição. Versões travadas em `Directory.Packages.props` e em `packages.lock.json`; o restore travado do CI impede mudança silenciosa.
2. **Não redistribuídos**: componentes nativos proprietários (Db2 `clidriver`, SDK do Informix). O usuário os instala; o perfil guarda só o caminho (opção do provedor, sem segredo). O conector verifica a presença e a versão na abertura, e a ausência é um erro `Dependency` com instruções, nunca uma falha obscura. Esses conectores só rodam após o ADR-MDA-004 definir o isolamento.
3. **Revisão de licença antes de cada driver entrar**: o ADR do driver registra a licença e, se não for OSI (caso do Oracle), o responsável aprova explicitamente. Nenhum driver novo sem esse registro.
4. **Registro por driver** (EAS §7.4): o ADR do driver traz pacote e versão, fornecedor, licença, plataformas, dependências e limitações; `THIRD-PARTY-NOTICES.md` guarda o resumo de licenças. Uma tabela única em `docs/connectors/README.md` já liga conector, driver e ADR.
5. **Atualização**: o driver muda apenas com uma nova versão do aplicativo (sem atualização automática de drivers). O critério de CVE é **alta ou crítica** (decisão do responsável). Revisão de dependências e CVEs a cada versão: `dotnet list package --vulnerable --include-transitive` no CI (falha em vulnerabilidade alta ou crítica) e Dependabot ou equivalente abrindo PRs. Um CVE crítico num driver gera uma versão de correção do aplicativo; a regra de pacotes fixados acima das versões vulneráveis (como SharpCompress e Snappier) continua valendo.
6. **Atualização automática do aplicativo** não é decidida aqui: pertence ao ADR-MDA-007 (empacotamento, assinatura e atualização por plataforma).

## Consequências

- Positivas: licenças respeitadas, distribuição reproduzível, sem canal de download de código e sem plugins, e o caminho de Db2 e Informix definido sem redistribuir binário da IBM.
- Negativas: o usuário de Db2 ou Informix precisa instalar o cliente nativo; correção de CVE depende do ciclo de versões do aplicativo; o instalador cresce com os drivers e SDKs de nuvem (risco já registrado no plano da Fase 6).
- Segurança: nenhum código é baixado em tempo de execução; o caminho do componente nativo vem de uma opção do perfil, validado e nunca executado por shell.
- Impacto no empacotamento: o ADR-MDA-007 precisa incluir os componentes nativos embutidos (DuckDB) por plataforma e arquitetura.

## Validação

- Teste ou verificação de CI que lista as dependências vulneráveis (diretas e transitivas).
- Conferência, a cada release, de que `THIRD-PARTY-NOTICES.md` cobre todo pacote distribuído, inclusive os transitivos (teste `ThirdPartyNoticesTests`, sobre os `packages.lock.json` do Desktop e do host auxiliar).
- Quando Db2 entrar: teste de que a ausência do cliente nativo gera o erro `Dependency` esperado, em Windows e Linux.
- Revisão deste ADR a cada release maior ou quando uma licença de driver mudar.

## Decisões do responsável (2026-12-21)

- Aceito não redistribuir componentes nativos proprietários (Db2, Informix): o usuário os instala.
- Aprovada a licença Oracle FUTC para o `Oracle.ManagedDataAccess.Core` já distribuído (ADR-MDA-032).
- Rigor de CVE: alta ou crítica; correções chegam apenas com uma nova versão do aplicativo.

## Decisões do responsável (2026-12-22)

- Aprovados os termos do `Microsoft.Data.SqlClient.SNI.runtime` (Microsoft Software License Terms, não OSI), usado pelo driver do SQL Server no Windows. O instalador (Fase 9) precisa levar termos ao usuário final que protejam o componente ao menos tanto quanto o contrato.
- Reconfirmada a aprovação do `Oracle.ManagedDataAccess.Core` sob os termos que o pacote realmente traz: *Oracle Free Distribution, Hosting, and Use Terms and Conditions* 1.0, e não a FUTC, como registrado em 21/12/2026.

## Trabalho decorrente (ainda não feito)

- Feito: workflow `dependencies.yml` (`dotnet list package --vulnerable --include-transitive`, falha em alta ou crítica, também semanal) e o Dependabot semanal já existente em `.github/dependabot.yml` (regra 5).
- O ADR-MDA-004 (isolamento de conectores nativos) continua Pendente e ainda bloqueia Db2 e Informix.
