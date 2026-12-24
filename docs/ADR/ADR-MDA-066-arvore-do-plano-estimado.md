# ADR-MDA-066: árvore do plano estimado

**Status:** Aprovado pelo responsável pelo produto (24/12/2026); implementado.
**Requisitos:** RF-MDA-052. Complementa o ADR-MDA-044.

## Contexto

O plano aparecia só como texto. O usuário quer ver as etapas em árvore, na página Consultas e no editor SQL, sem executar a instrução.

## Decisão

- Porta própria `IPlanProvider` (`IDatabaseConnector.Plans`), separada do monitoramento, porque SQLite e DuckDB têm plano e não têm monitoramento.
- Um só modelo (`PlanNode`: operação, objeto, índice, linhas estimadas, custo, detalhes e filhos). O que o banco não informa fica vazio.
- Um leitor por banco, sobre o formato estruturado de cada um: PostgreSQL `EXPLAIN (FORMAT JSON)`, SQL Server `SET SHOWPLAN_XML`, MySQL e MariaDB `EXPLAIN FORMAT=JSON`, SQLite `EXPLAIN QUERY PLAN`, DuckDB `EXPLAIN (FORMAT JSON)`.
- **Nunca há árvore parcial:** se faltar um campo que o banco sempre informa, mostra-se só o texto original. O texto original fica sempre disponível e pode ser copiado.
- Continua proibido o `ANALYZE` (ADR-MDA-044): o texto precisa começar por uma instrução planejável.
- A etapa mais cara é a de maior custo próprio (o custo menos o dos filhos); sem custo (SQLite e DuckDB), nenhuma é marcada.
- O leitor de XML do SQL Server recusa DTD, e todos limitam nós e profundidade, pois o texto vem do servidor.
- O texto usado pelo assistente de IA não muda.
- Em sessão somente leitura do SQL Server, os comandos enviados com `SHOWPLAN` ligado não passam pela transação de guarda (ADR-MDA-011): nesse modo o servidor só compila. A conexão volta à guarda quando o modo é desligado.

## Comparação e visão gráfica

- Um plano pode ser guardado, por conexão e só na memória, e comparado com outro: as etapas iguais (mesma operação e objeto) são alinhadas em ordem; o resto aparece como etapa nova ou que saiu.
- A visão gráfica desenha a mesma árvore em caixas, sem pacote novo; um clique seleciona a etapa.

## Fora deste ADR

Execução real com medição (ADR-MDA-068). Bancos não relacionais, Oracle, Firebird e Db2 não têm esta porta.

## Limites conhecidos

PostgreSQL, MySQL e MariaDB são testados com exemplos gravados localmente; contra servidores reais só no CI. Aurora DSQL e SingleStore não têm a porta.
