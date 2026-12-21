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
| Explorador | Servidor → bancos → schemas → tabelas, views, sequences, funções, procedures → colunas, constraints, índices, triggers |
| DDL | Tabelas montadas a partir do catálogo (colunas, chaves, FKs, checks, defaults, índices); views, funções, procedures e triggers pela definição guardada no servidor (`sys.sql_modules`) |

## Somente leitura em detalhe

O conector compara as linhas afetadas e os bloqueios de escrita (X, IX, SIX, Sch-M, BU) que a sessão mantém fora do tempdb (`sys.dm_tran_locks`) antes e depois do comando. Ler essa visão exige `VIEW SERVER STATE`. Sem a permissão, só as linhas afetadas são verificadas, e um DDL que não afeta linhas é desfeito sem erro (nada fica gravado). `ApplicationIntent=ReadOnly` também é enviado, para réplicas legíveis de grupos de disponibilidade. Lotes com `COMMIT` ou `ROLLBACK` são recusados.

## Limitações

- Tipos CLR (`geography`, `geometry`, `hierarchyid`) aparecem como marcador (`<geography>`), porque o `Microsoft.SqlServer.Types` não é distribuído.
- Metadados exigem SQL Server 2017 ou posterior (`STRING_AGG`).
- A proteção de somente leitura previne acidentes; a definitiva é um login só com `db_datareader`.
- Testes locais no Windows: `MDA_TEST_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True`. Os testes de senha errada são pulados com autenticação integrada.

## Administração (Sprint 21, ADR-MDA-020)

Todas as ações geram T-SQL; renomear usa `sp_rename` e não atualiza objetos dependentes (aviso na prévia).
