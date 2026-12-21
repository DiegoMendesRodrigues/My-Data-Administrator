# ADR-MDA-030 — Serviços gerenciados com usuário e senha

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.1 e §3.5, RF-MDA-001, RNF-MDA-014 |

## Contexto

Aurora, AlloyDB, Cloud SQL, Azure SQL e SingleStore falam os protocolos do PostgreSQL, MySQL e SQL Server, mas têm limites próprios (Azure SQL Database não enxerga outros bancos; SingleStore não aplica chaves estrangeiras). Um "tipo de serviço" dentro do perfil esconderia essas diferenças da matriz de capacidades.

## Decisão

1. **Um ID de conector por serviço**, como subclasse do conector que reaproveita (`PostgreSqlConnector`, `SqlServerConnector`, `MySqlFamilyConnector`): `aurora-postgresql`, `alloydb`, `cloudsql-postgresql`, `aurora-mysql`, `cloudsql-mysql`, `singlestore`, `azure-sql`, `azure-sql-mi`, `cloudsql-sqlserver`. Cada um tem ID, nome, manifesto e documento próprios. Nenhum pacote novo.
2. **Manifesto por serviço.** A base expõe um gancho (`Adjust`) para o serviço trocar só as capacidades que diferem. `azure-sql`: `metadata.browse` Parcial (um banco por conexão). `singlestore`: capacidades Parciais, com o aviso de que não foi verificado contra um servidor (serviço pago, fora do CI).
3. **Dialeto compartilhado.** Aurora, AlloyDB e Cloud SQL usam o dialeto do SQL Engine e o dialeto de esquema do motor base (`postgresql`, `mysql`, `sqlserver`): trocar de um serviço para outro não perde tipos nativos. SingleStore usa o lexer do MySQL.
4. **Só usuário e senha** nesta sprint; a identidade externa (IAM, Entra ID) é da Sprint 36.
5. **Testes.** Um serviço por protocolo roda a suíte de contrato contra o servidor da família (Aurora PostgreSQL, Aurora MySQL, Azure SQL Managed Instance); os demais herdam o mesmo código.

## Consequências

- Os serviços reais (Aurora, AlloyDB, Cloud SQL, Azure SQL, SingleStore) não são testados no CI: o aceite manual contra contas reais é do responsável pelo produto.
- A matriz de capacidades passa a ter 19 conectores.
