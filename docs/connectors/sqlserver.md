# SQL Server (`sqlserver`)

Conector P1. Decisão do driver: [ADR-MDA-011](../ADR/ADR-MDA-011-driver-sqlserver.md).

| Item | Comportamento |
|---|---|
| Driver | Microsoft.Data.SqlClient 7.1 (SNI nativo no Windows, gerenciado no Linux) |
| Endereço | `host`, `host:porta` ou `host\instância`. Banco do perfil, ou `master` |
| Autenticação | SQL (senha do cofre) ou integrada (Windows/Kerberos) quando não há senha |
| TLS | Sempre cifrado (`Encrypt=Mandatory`); `Exigir TLS` também valida certificado e nome do host |
| Somente leitura | Sem modo de sessão no servidor: cada comando roda numa transação (ou savepoint) que é desfeita, com erro `Forbidden` se o comando gravou algo (detalhes abaixo) |
| Cancelamento | Sinal de atenção do TDS; a transação continua aberta (`XACT_ABORT` desligado) |
| Outros bancos | Pasta "Bancos de dados": cada banco diferente do da conexão abre a própria sessão, com a mesma credencial e o mesmo limite de sessões ([ADR-MDA-072](../ADR/ADR-MDA-072-nivel-bancos-de-dados.md)) |
| Explorador | Servidor → bancos → schemas → tabelas, views, sequences, funções, procedures → colunas, constraints, índices, triggers; no schema, pastas "Sinônimos" e "Triggers" (de todas as tabelas) |
| DDL | Tabelas montadas a partir do catálogo (colunas, chaves, FKs, checks, defaults, índices); views, funções, procedures e triggers pela definição guardada no servidor (`sys.sql_modules`) |

## Somente leitura em detalhe

O conector compara as linhas afetadas e os bloqueios de escrita (X, IX, SIX, Sch-M, BU) que a sessão mantém fora do tempdb (`sys.dm_tran_locks`) antes e depois do comando. Ler essa visão exige `VIEW SERVER STATE`. Sem a permissão, só as linhas afetadas são verificadas, e um DDL que não afeta linhas é desfeito sem erro (nada fica gravado). `ApplicationIntent=ReadOnly` também é enviado, para réplicas legíveis de grupos de disponibilidade. Lotes com `COMMIT` ou `ROLLBACK` são recusados.

## Limitações

- O `Microsoft.SqlServer.Types` não é distribuído: `geometry` e `geography` são lidos dos bytes do tipo (mapa, ADR-MDA-079); curvas, `FullGlobe` e `hierarchyid` aparecem como marcador.
- Metadados exigem SQL Server 2017 ou posterior (`STRING_AGG`).
- A proteção de somente leitura previne acidentes; a definitiva é um login só com `db_datareader`.
- Testes locais no Windows: `MDA_TEST_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True`. Os testes de senha errada são pulados com autenticação integrada.

## Administração (Sprint 21, ADR-MDA-020)

Todas as ações geram T-SQL; renomear usa `sp_rename` e não atualiza objetos dependentes (aviso na prévia).

## Monitoramento e backup (Fase 7, ADR-MDA-042 a 046)

Sessões e bloqueios (`sys.dm_exec_sessions`, `sys.dm_exec_requests`), métricas, consultas custosas (`sys.dm_exec_query_stats`) e plano estimado por `SET SHOWPLAN_TEXT` (a consulta não roda). Exige `VIEW SERVER STATE`. **Backup e restauração** usam `BACKUP`/`RESTORE DATABASE` com **caminho do servidor** (a pasta precisa existir no servidor e ser gravável pelo serviço). Restaurar é risco alto: prévia, confirmação e auditoria. Transações e métricas de cache **não foram verificadas no LocalDB**. Azure SQL, Azure SQL MI e Cloud SQL SQL Server herdam o monitoramento sem teste próprio (no Azure SQL Database o tamanho é só o do banco da conexão). Azure SQL e Azure SQL MI não oferecem backup nem restauração; no Cloud SQL SQL Server o provedor pode recusar `BACKUP`.

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

Mapa: `geometry` e `geography`; curvas e `FullGlobe` continuam como o nome do tipo. Sem fotografia na comparação de dados: não altere os dados enquanto compara.
