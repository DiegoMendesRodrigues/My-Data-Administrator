# ADR-MDA-021 — Edição de dados, versão 2

| Campo | Valor |
|---|---|
| Status | Aprovado (emenda o ADR-MDA-018) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-031 |
| Substitui | — |

## Decisão

1. **Chave de linha.** Além da chave primária, uma tabela sem PK passa a ser editável quando tem um **índice único, sem predicado, sem expressão e sem colunas incluídas, cujas colunas são todas NOT NULL**. Escolhe-se o de menos colunas (desempate pelo nome). O provider de metadados marca essas colunas com a propriedade `row_key` (`DatabaseObject.RowKeyProperty`, `IsRowKey`); `BrowseColumnDto.IsPrimaryKey` passa a significar "identifica a linha", o que reaproveita a paginação por chave, o `UPDATE`/`DELETE` por chave e a regra de exatamente 1 linha afetada. O explorador continua mostrando "PK" só para chave primária de verdade. No DuckDB valem as constraints `UNIQUE` e os índices únicos (lidos de `duckdb_indexes()`).
2. **Colar várias células.** O texto tabulado da área de transferência é aplicado a partir da linha selecionada e da coluna atual, uma pendência de `UPDATE` por linha (o fluxo de salvar, confirmar e auditar é o de sempre). A colagem é **tudo ou nada**: linhas além da página, colunas além da tabela, coluna-chave ou coluna não editável recusam o conjunto inteiro. Célula vazia é NULL, exceto em coluna de texto.
3. **Binário.** Valores binários passam a ser editados como **texto hexadecimal** (com ou sem `0x`, espaços permitidos), até **8 KiB**; acima disso o campo é somente leitura. Fica **fora**: substituir o valor por um arquivo (adiado) e editor hexadecimal de bytes.
4. **Resultados do editor.** Não há parser (ADR-008 pendente). Só um `SELECT` simples de uma tabela, sem junção, subconsulta, função, agrupamento, união, alias nem nome entre aspas (`ISimpleSelectAnalyzer`), oferece **"Editar a tabela de origem"**, que abre a tabela inteira na grade editável (o filtro `WHERE` do resultado não é levado). A tabela precisa estar carregada no explorador e ser única; senão o botão não aparece. Qualquer outro resultado continua somente leitura.

## Consequências

Cada conector novo precisa calcular a chave de linha (`RowKeySql` ou equivalente). Os testes de contrato cobrem SQLite, DuckDB e SQL Server localmente; PostgreSQL, MySQL e MariaDB só rodam no CI.
