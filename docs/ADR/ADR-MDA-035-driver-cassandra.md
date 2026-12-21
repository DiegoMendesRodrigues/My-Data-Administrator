# ADR-MDA-035 — Driver do conector Cassandra (DataStax C# driver), somente leitura

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.4 (Cassandra P3), RF-MDA-001 a 007, RF-MDA-030, RNF-MDA-012, RNF-MDA-014; padrão dos ADR-MDA-023, 024 e 034 |

## Contexto

O Cassandra fala CQL, um dialeto parecido com SQL, mas sem junções, sem `OFFSET` e com filtros restritos. Os NoSQL novos da Fase 6 são somente leitura.

## Decisão

1. **Driver: `CassandraCSharpDriver` 3.23.0** (DataStax, Apache 2.0, gerenciado), o driver oficial; Windows e Linux sem componente nativo.
2. **Endereço.** `host[:porta]` (padrão 9042), vários pontos de contato separados por vírgula; nunca esquema, usuário ou senha. O campo banco/catálogo é o keyspace opcional. Usuário e senha (`PasswordAuthenticator`) com a senha do cofre; TLS validado pelo sistema quando o perfil exige.
3. **Somente leitura.** O texto enviado é **uma única instrução `SELECT`**: `CqlGuard` (verificação léxica que pula comentários, aspas e `$$`) recusa qualquer outra antes de chegar ao driver. O dialeto `cassandra` do SQL Engine é o ANSI, em que `SELECT` é leitura e o resto não. Capacidades de escrita Não suportadas; sem exportação nem transferência.
4. **Metadados** pelo esquema que o driver mantém: keyspaces (sem os `system*`), tabelas, views materializadas (por `system_schema.views`), colunas (chave de partição e de agrupamento marcadas como chave) e índices secundários.
5. **Abrir dados.** CQL não tem `OFFSET`: a página pede `LIMIT deslocamento + tamanho + 1` e o executor descarta as primeiras linhas (parâmetro reservado `mda_skip`). Filtros (igual e comparações) viram parâmetros nomeados convertidos ao tipo da coluna depois do `PREPARE`, com `ALLOW FILTERING`; ordenação não é suportada, pois CQL não ordena por coluna arbitrária.
6. **Valores.** Coleções viram JSON, `varint`, `inet`, `timeuuid`, `date`, `time` e `duration` viram texto; o resto segue o tipo do driver. As linhas chegam página a página (1.000), no máximo 10.001 em resultados interativos.
7. **Cancelamento.** O driver não cancela uma consulta em andamento: a chamada deixa de esperar na hora e o servidor termina a consulta (capacidade Parcial).
8. **Testes.** Integração contra o Cassandra 5 (`MDA_TEST_CASSANDRA=host:porta`, sem autenticação) no job Ubuntu do CI, com heap reduzido.

## Consequências

- A matriz de capacidades ganha o conector `cassandra`.
