# Fase 2 — Conectores prioritários (Sprints 5 a 10)

O DADS §22 detalha só a Fase 1 (Sprints 0 a 4). Este plano desdobra o estágio 2 do roadmap da EFT (§13 e §25) em sprints, mantendo as regras do DADS: caminhos verticais pequenos, só os projetos usados e nenhuma decisão irreversível sem ADR.

**Condição de saída da fase (EFT §25):** SQL Server, PostgreSQL, MySQL, MariaDB, SQLite e DuckDB com conexão, metadados e operações declaradas testadas.

**Situação:** Sprints 5 a 10 implementadas (PRs empilhados, mergeados em ordem). Evidências da saída: a suíte `ConnectorContractTests` e os testes de integração de cada conector rodam no CI (servidores em containers no Ubuntu, obrigatórios por `MDA_REQUIRE_TEST_SERVERS`), e a [matriz de capacidades](../connectors/README.md) é conferida contra os manifestos por `CapabilityMatrixTests`.

| Sprint | Entrega | Requisitos |
|---|---|---|
| 5 | Base ADO.NET compartilhada (`Connectors.Relational.Common`), infraestrutura de testes com bancos descartáveis no CI, conector **PostgreSQL** (ADR-MDA-010) | RF-MDA-003 a 006, RF-MDA-010, RF-MDA-023, CA-MDA-009 |
| 6 | Conector **SQL Server** (ADR-MDA-011) | idem |
| 7 | Conectores **MySQL** e **MariaDB** (ADR-MDA-012) | idem |
| 8 | Conector **DuckDB** (ADR-MDA-013): consultas sobre CSV, Parquet e JSON | idem, EFT §3.5 (diretrizes DuckDB) |
| 9 | Gestão de conexões (editar, duplicar, excluir, agrupar) e explorador (filtro, propriedades, DDL) | RF-MDA-001, RF-MDA-002, RF-MDA-011 |
| 10 | Encerramento da fase: matriz de capacidades por conector, documentação dos conectores, revisão do CI | EFT §25, RF-MDA-015 |

## Regras

- **Drivers:** cada conector usa um driver oficial ou maduro, registrado em ADR **Proposto** no mesmo PR (fluxo de `docs/ADR/README.md`); o merge do PR aprova o ADR. A distribuição e a atualização dos drivers (ADR-MDA-002) continuam pendentes: nenhum instalador ou download de driver em tempo de execução.
- **Isolamento:** só entram conectores que rodam no processo sem isolamento (drivers gerenciados, ou o DuckDB embarcado). Conectores que exigiriam processo auxiliar esperam o ADR-MDA-004.
- **Base comum:** `Connectors.Relational.Common` é uma biblioteca, não um conector: não implementa `IDatabaseConnector` e só os conectores a referenciam (verificado em `tests/Architecture`).
- **Somente leitura (RF-MDA-004):** além do bloqueio da aplicação (`ConservativeStatementClassifier`), cada conector usa o mecanismo do próprio servidor quando existe (transação somente leitura no PostgreSQL e no MySQL/MariaDB, `ACCESS_MODE=READ_ONLY` no DuckDB). No SQL Server, sem modo de sessão equivalente, o conector executa a instrução numa transação e a desfaz se ela gravou algo (ADR-MDA-011). A autorização final continua sendo do SGBD: perfis somente leitura devem usar logins sem permissão de escrita.
- **TLS (RNF de segurança):** `Exigir TLS` valida certificado e nome do host; sem ele, o conector prefere TLS quando o servidor oferece.
- **Testes:** cada conector herda `ConnectorContractTests`. Os servidores rodam em containers descartáveis no job Ubuntu do CI e a string de conexão de administração vem de uma variável de ambiente (`MDA_TEST_POSTGRES`, `MDA_TEST_SQLSERVER`, `MDA_TEST_MYSQL`, `MDA_TEST_MARIADB`). Sem a variável, os testes desse servidor são pulados (no Windows do CI e em máquinas sem Docker). Cada execução cria um banco próprio e o remove no final.
- **Fora do escopo da fase:** editor SQL completo (ADR-MDA-001), diagramas (ADR-MDA-005), histórico de SQL (ADR-MDA-006) e conectores P2/P3.
