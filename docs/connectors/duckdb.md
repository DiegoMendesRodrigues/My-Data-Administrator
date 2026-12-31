# DuckDB (`duckdb`)

Conector prioritário para análise local, embutido como o SQLite. Decisão do driver: [ADR-MDA-013](../ADR/ADR-MDA-013-driver-duckdb.md).

| Item | Comportamento |
|---|---|
| Driver | DuckDB.NET.Data.Full 2.0 (motor nativo para Windows, Linux e macOS, com parquet, json e icu embutidas) |
| Endereço | Caminho de um arquivo existente ou `:memory:`. O conector **nunca cria arquivo** (`duckdb.file_not_found`) |
| Autenticação | `None` |
| Somente leitura | `ACCESS_MODE=READ_ONLY`. `:memory:` não pode ser somente leitura (`duckdb.read_only_memory`) |
| Extensões | `autoinstall_known_extensions=false` e `allow_community_extensions=false`: nada é baixado em tempo de execução (ADR-MDA-002) |
| Cancelamento | `DbCommand.Cancel`, que interrompe a consulta; o trabalho roda no thread pool porque o driver bloqueia |
| Explorador | Bancos anexados → schemas → tabelas, views, sequences, macros → colunas, constraints, índices |
| DDL | Coluna `sql` do catálogo; sequences e macros reconstruídas com nome qualificado |

## Arquivos CSV, Parquet e JSON

Com `:memory:` ou um arquivo de banco, consulte arquivos diretamente:

```sql
SELECT * FROM 'vendas.csv';
SELECT cliente, sum(total) FROM read_parquet('pedidos/*.parquet') GROUP BY cliente;
SELECT * FROM read_json_auto('eventos.json');
```

## Limitações

- `COPY ... TO` e `EXPORT DATABASE` gravam em arquivos externos, e o `READ_ONLY` do motor não os barra. Em perfis somente leitura, o classificador da aplicação os bloqueia.
- Constraints não têm script próprio, pois fazem parte da tabela (capacidade `Parcial`).
- Só isolamento snapshot. Valores aninhados (LIST, STRUCT, MAP) aparecem como texto (`[1, NULL, 3]`, `{x: 5}`).
- No mesmo processo, um arquivo aberto em leitura e escrita não pode ser aberto somente leitura ao mesmo tempo.
- A biblioteca nativa roda no processo: uma falha nativa derruba o aplicativo (insumo do ADR-MDA-004).

## Administração (Sprint 21, ADR-MDA-020)

Todas as ações geram DDL do dialeto. **Renomear tabela** é Parcial: falha se um índice ou outro objeto depende dela.

## Backup (Fase 7, ADR-MDA-046)

`EXPORT DATABASE` grava uma pasta (esquema e dados em Parquet ou CSV) e `IMPORT DATABASE` a lê de volta. Restaurar é de risco alto (prévia, confirmação, auditoria). Sem monitoramento.

## Servidor (ADR-MDA-065)

Com autenticação "Usuário e senha", o perfil é o host e a porta (5432) de um servidor DuckDB que fala o protocolo do PostgreSQL. O SQL continua o do DuckDB. Somente leitura é garantido só pelo aplicativo (não há `ACCESS_MODE`), e extensões e arquivos são os do servidor. A conexão só é aberta com TLS quando o servidor está em outro computador, mesmo sem "Exigir TLS", que também confere o certificado; em `localhost` o TLS é usado se o servidor oferecer. **Não verificado contra um servidor real.**

## Vacuum

Vacuum de tabela e do banco de dados: `VACUUM ANALYZE`, que só atualiza as estatísticas e não libera espaço em disco. Passa pela mesma prévia, confirmação e auditoria das outras ações de administração.

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

A busca em definições cobre views e macros. `GEOMETRY` não é desenhado no mapa (o driver não o lê).
