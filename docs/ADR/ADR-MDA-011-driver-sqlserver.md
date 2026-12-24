# ADR-MDA-011 — Driver do conector SQL Server

| Campo | Valor |
|---|---|
| Status | Aprovado |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-003, RF-MDA-004, RF-MDA-005, RF-MDA-006, RF-MDA-010, RF-MDA-011, RF-MDA-023, CA-MDA-009 |
| Substitui | — |

## Contexto

O SQL Server é conector P1 da Fase 2 (EFT §3.5 e §25). O conector precisa de autenticação SQL e integrada, TLS validado, execução assíncrona e cancelável, transações, metadados e modo somente leitura, no processo do app em Windows e Linux.

## Opções consideradas

1. **Microsoft.Data.SqlClient** (MIT, driver oficial da Microsoft) — ADO.NET assíncrono, cancelamento por `CancellationToken` (sinal de atenção do TDS), TLS com validação, autenticação SQL, Windows e Kerberos. No Windows usa a biblioteca nativa SNI, do pacote `Microsoft.Data.SqlClient.SNI.runtime`, que não é MIT: tem termos próprios da Microsoft, que permitem redistribuí-la como parte do aplicativo; no Linux é gerenciado. A versão 7 não traz mais o Azure SDK como dependência.
2. **System.Data.SqlClient** — legado, sem evolução.
3. **ODBC (msodbcsql)** — exigiria driver instalado no sistema.

## Decisão

Opção 1, versão 7.1.x. Regras do conector:
- `Endpoint` é `host`, `host:porta` (vira `host,porta`) ou `host\instância`; banco padrão `master`;
- com senha no cofre, autenticação SQL; sem senha, autenticação integrada (Windows ou Kerberos);
- conexão sempre cifrada (`Encrypt=Mandatory`); `Exigir TLS` também valida o certificado e o nome do host (`TrustServerCertificate=false`). Sem ele, o certificado não é validado, como o `Prefer` do PostgreSQL;
- sem pool, `MultipleActiveResultSets=false`, `Application Name=My Data Administrator`;
- **somente leitura:** o SQL Server não tem modo de sessão somente leitura. Em perfis somente leitura, cada comando roda numa transação (ou num savepoint da transação do usuário), que é desfeita no fim. Se o comando alterou dados, o conector devolve erro `Forbidden`. A detecção usa as linhas afetadas e, quando o login pode ler `sys.dm_tran_locks` (VIEW SERVER STATE), os bloqueios de escrita (X, IX, SIX, Sch-M, BU) que a transação passou a manter fora do tempdb, o que também pega DDL. Uma leitura em READ COMMITTED nunca mantém esses bloqueios; a contagem de registros de log, usada antes, falhava de forma intermitente no CI porque o motor registra trabalho de fundo (estatísticas, worktables) durante leituras. Se o lote encerrar a transação (`COMMIT` ou `ROLLBACK` no texto), o conector devolve erro; o classificador da aplicação já bloqueia esses comandos em perfis somente leitura. `ApplicationIntent=ReadOnly` também é enviado, para grupos de disponibilidade com réplica legível;
- cancelar um comando não aborta a transação (`XACT_ABORT` desligado). Por isso um resultado truncado cancela o restante também dentro de transação.

## Consequências

- Um pacote novo (`Microsoft.Data.SqlClient`), com SNI nativo no Windows, que roda no processo sem isolamento (ADR-MDA-004 não se aplica).
- A proteção de somente leitura previne acidentes, mas não substitui permissões. Sem VIEW SERVER STATE, um DDL que não afeta linhas é desfeito sem erro (nada fica gravado). A proteção definitiva é um login só com leitura (`db_datareader`).
- Tipos CLR (geography, geometry, hierarchyid) aparecem como marcador, porque o `Microsoft.SqlServer.Types` não é distribuído.
- Metadados exigem SQL Server 2017 ou posterior (`STRING_AGG`).

## Validação

`ConnectorContractTests` e `Integration.SqlServer` rodam no CI (Ubuntu) contra um container `mcr.microsoft.com/mssql/server:2022-latest` (edição Developer, só para testes); sem a variável `MDA_TEST_SQLSERVER` os testes são pulados.

**Aprovação:** aprovado em 2026-12-19 pelo merge do PR #6.

## Complemento (2026-12-24): sequências escapam da transação

O SQL Server não devolve um número de sequência quando a transação é desfeita. `SELECT NEXT VALUE FOR` numa sessão somente leitura consumia valores, e a mensagem "a alteração foi desfeita" não valia para eles (além de só aparecer na primeira execução). O classificador do T-SQL passa a tratar `NEXT VALUE FOR` como escrita, o que bloqueia o comando antes de executar em perfil somente leitura e pede confirmação em produção. A proteção de somente leitura do conector continua não cobrindo sequências chamadas de dentro de procedimentos ou funções: para isso, use um login sem permissão de `UPDATE` na sequência.
