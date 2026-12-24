# ADR-MDA-068: execução real para medir o plano

**Status:** Proposto (24/12/2026); **não implementado**. Precisa de aprovação do responsável pelo produto.
**Requisitos:** RF-MDA-052. Muda o ADR-MDA-044, que proíbe `ANALYZE`.

## Contexto

O plano estimado (ADR-MDA-066) não diz quantas linhas cada etapa realmente leu nem quanto tempo levou. Para isso o banco precisa **executar** a instrução.

## Proposta

- Ação separada, "Executar e medir", nunca o padrão nem um atalho de tecla.
- **Somente instruções que o classificador reconhece como leitura.** Escrita, esquema, administrativo e desconhecido são recusados. Uma função chamada num `SELECT` ainda pode alterar dados: por isso o comando roda numa transação que é sempre desfeita (ou na guarda de somente leitura do SQL Server, ADR-MDA-011).
- Confirmação em todo ambiente, com o texto exato. Em produção, aviso forte de que a consulta vai rodar de verdade e consumir o servidor.
- Tempo limite obrigatório e botão Cancelar.
- Formatos: PostgreSQL `EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)`; SQL Server `SET STATISTICS XML ON`; MySQL 8.4 `EXPLAIN ANALYZE` (texto em árvore, leitor próprio); MariaDB `ANALYZE FORMAT=JSON`; DuckDB `EXPLAIN (ANALYZE, FORMAT JSON)`. SQLite não oferece.
- Versões mínimas com garantia: PostgreSQL 15, MySQL 8.4, MariaDB 10.11; anteriores, melhor esforço.
- Auditoria de cada execução, sem texto nem valores. Histórico como o das consultas.
- A árvore ganha linhas reais, tempo e repetições, e destaca a diferença grande entre estimado e real.

## Riscos

- A consulta pesada roda de fato, com bloqueios e custo no servidor, mesmo desfeita depois.
- Efeitos fora da transação (sequências, `dblink`, funções externas) não são desfeitos.
- No SQL Server o plano real muda o que volta da execução; os resultados são descartados.

## Decidido

- Em produção, **permitir com aviso forte** (responsável pelo produto, 24/12/2026).

## A decidir

- Perfil somente leitura: proposto **permitir**, pois é leitura e a transação é desfeita.
