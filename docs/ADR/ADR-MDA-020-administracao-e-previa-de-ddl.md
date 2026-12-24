# ADR-MDA-020 — Administração básica e prévia de DDL

| Campo | Valor |
|---|---|
| Status | Aprovado (conferir a seção "Decisões de detalhe" no PR) |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-012 a RF-MDA-015, CA-MDA-007, RN-MDA-009 |
| Substitui | — |

## Contexto

A Sprint 21 entrega as ações administrativas básicas: criar, renomear, esvaziar e excluir tabela; criar e excluir índice. Elas mudam o esquema, algumas apagam dados e o texto do DDL difere por SGBD. O usuário precisa ver exatamente o que vai rodar, o alvo e o risco antes de confirmar, e a falha do servidor (permissão, dependência, já existe) precisa chegar distinta.

## Decisão

- **Contrato.** `IDatabaseConnector.AdminActions` (`IAdminActionProvider.Build`) devolve um `AdminScript` (texto, destrutivo, alvo, notas). O texto é puro, sem parâmetros: todo identificador é citado pelo dialeto (`RelationalAdminBuilder` em `Connectors.Relational.Common`) e o único literal é o novo nome no `sp_rename`. Nunca `IF EXISTS`, `CASCADE` nem opções online. Nomes inválidos (vazios, com controle, espaço nas bordas, acima do limite do SGBD) são recusados, não aparados.
- **Capacidades.** Seis chaves (`admin.table.create|rename|truncate|drop`, `admin.index.create|drop`). `Complete` em todos, exceto SQLite `truncate` (Parcial: gera `DELETE FROM`) e DuckDB `rename` (Parcial: falha com dependência). Permissão não entra no manifesto: é do momento.
- **Prévia e confirmação.** `PreviewAdminActionUseCase` gera o script, avalia o risco e emite um token ligado ao SHA-256 do texto; não executa nem audita. `ExecuteAdminActionUseCase` **gera o script de novo** (o pedido nunca traz script), reavalia, e só roda com o token da prévia (uso único, 2 minutos, ligado à sessão). Perfil somente leitura bloqueia e audita.
- **Risco.** Intenção `SchemaChange`; destrutivo em excluir/esvaziar tabela e excluir índice. Vale o maior risco entre o declarado pelo conector e o do `IStatementRiskAnalyzer`; se o classificador vir o script como leitura, `admin.script_inconsistent`.
- **Auditoria.** Operação `admin.<ação>`, com hash, alvo e resultado, nunca o texto. Nada vai ao histórico de SQL.
- **Erros (RF-MDA-015).** Detecção reativa pela categoria do erro do driver (`Authorization`, `Dependency`, `Conflict`, `NotFound`, `UnsupportedCapability`), mapeada nos cinco providers; a interface mostra uma mensagem por tipo.
- **Fora do escopo.** DEFAULT, chaves estrangeiras, CHECK, identidade e `ALTER COLUMN` ficam para a Fase 5 (modelagem).

## Decisões de detalhe (para conferência do responsável)

1. Tipos portáveis (`Integer`, `BigInteger`, `Decimal`, `Text`, `Boolean`, `Date`, `DateTime`, `DateTimeOffset`, `Guid`, `Binary`) mapeados por dialeto; MySQL/MariaDB não guardam o fuso (`DATETIME(6)`, com aviso).
2. Token sempre exigido, também em desenvolvimento: o botão Executar da prévia é a confirmação, sem clique extra.
3. Sem consulta prévia de privilégios: a permissão é conhecida pelo erro do servidor (limitação aceita).
4. Um só comando, sem transação explícita (DDL atômico por dialeto) e sem o tempo limite padrão (índice em tabela grande é lento), mas cancelável.
5. Excluir índice usa a tabela como alvo e o nome do índice digitado (o SQL Server não lista índices no explorador).

## Consequências

Cada conector novo precisa de um `RelationalAdminBuilder` com seu dialeto e das seis chaves no manifesto. A prévia mostra sempre o texto exato, o que torna o roteiro do CA-MDA-007 verificável.

## Complemento (24/12/2026): Vacuum

A pedido do responsável pelo produto, o conjunto fechado ganhou `VacuumTable` e `VacuumDatabase`, no mesmo fluxo de prévia, confirmação e auditoria (`admin.vacuum.table`, `admin.vacuum.database`).

- Existe só onde o banco tem o comando: PostgreSQL (`VACUUM`), DuckDB (`VACUUM ANALYZE`, que só atualiza estatísticas) e SQLite (apenas o banco). O Aurora DSQL, SQL Server, MySQL/MariaDB, Oracle, Firebird e Db2 ficam sem o item.
- Sem chave em `CapabilityKeys`: quem responde é o `IAdminActionProvider` (`SupportsVacuumTable`, `SupportsVacuumDatabase`), como nas portas `Monitoring` e `Backup`.
- Conexão somente leitura não oferece o item e o caso de uso o bloqueia.
- Não foi executado contra um PostgreSQL real nesta máquina; o contrato o roda no CI (Ubuntu), em SQLite e em DuckDB.
