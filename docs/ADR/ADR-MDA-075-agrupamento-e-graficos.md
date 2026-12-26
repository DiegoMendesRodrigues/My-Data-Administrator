# ADR-MDA-075 — Agrupamento, cálculos e gráficos sobre o resultado

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado nas Sprints 75 a 77 (25/12/2026): agregado do servidor conferido com o da consulta em SQLite, DuckDB e SQL Server LocalDB; PostgreSQL, MySQL e MariaDB só no CI; aceite manual de acessibilidade não feito. |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-037, RF-MDA-030, RNF-MDA-007 |
| Substitui | — |

## Contexto

A grade mostra linhas, mas não soma, agrupa nem desenha. O risco principal é enganar: uma soma sobre as 200 linhas carregadas não é a soma da tabela. O `MetricChart` só desenha uma série no tempo e está ligado ao `MetricPointDto` do monitoramento.

## Opções consideradas

**Cálculo**

1. **Local sobre o carregado e no servidor para a tabela inteira** — exato nos dois alcances; exige `GROUP BY` por dialeto e que os dois caminhos concordem.
2. **Sempre local** — um só código, mas a tabela inteira viria pela rede.
3. **Embrulhar a consulta do usuário em `SELECT ... FROM (...)`** — falha com `ORDER BY`, CTE e colunas repetidas em alguns dialetos.

**Gráfico**

1. **Desenho próprio**, como o diagrama ER (ADR-005) e o `MetricChart` — sem pacote, com controle de tema e acessibilidade; menos tipos de gráfico.
2. **Biblioteca de gráficos** — mais recursos, porém mais uma dependência presa à versão do Avalonia.

## Decisão

Opção 1 nos dois casos, sem pacote novo.

- **Três alcances, sempre escritos na tela:**
  - **Linhas carregadas:** `IRowAggregator`, puro, no projeto novo `Engines/Data`, sobre `ResultRowViewModel.Raw` e os filtros da grade.
  - **Tabela inteira:** `IDataBrowseProvider.BuildAggregateCommand`, com `GROUP BY` do dialeto e os filtros ativos. Tem implementação padrão "não suportado".
  - **Consulta inteira:** reexecuta a leitura por `IStreamingQueryExecutor` e agrega em fluxo no `IRowAggregator`, sem alterar o SQL.
- **Cálculos:** contagem, distintos, nulos, soma, média, mínimo e máximo. Agrupa por até 3 colunas, numa aba de resultado nova.
- **Mesma semântica nos dois caminhos:** nulos fora da soma e da média; média de inteiros com decimais (o SQL Server trunca); soma de inteiros num tipo maior, e estouro vira erro, nunca valor errado; `float` marcado como aproximado. Grupos de texto seguem a colação no servidor e a comparação exata no local, e a tela diz isso.
- **Gráficos:** `ChartModel` (sem Avalonia) e o controle `DataChart`, com barras, linhas, dispersão e pizza, e gravação em PNG.
- **Limites:** 10.000 grupos, 1.000 pontos e 10 séries. O corte é avisado; "distintos" no caminho em fluxo tem limite de memória e, se passar, informa "não calculado".
- **NoSQL:** só linhas carregadas.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** "Agrupar e calcular..." e "Gráfico..." na barra da grade e no menu da célula (`ResultGridView`). Ícones: `Chart`, que já existe, e `Sum`, novo. Entradas `gridGroup` e `gridChart` no `ShortcutRegistry`.
- **Tela.** O resultado abre numa aba de resultado, com a grade atual. O gráfico é mais uma visão ao lado de Grade, Texto e Registro (`SetViewCommand`).
- **Progresso.** Linhas carregadas: só aparece se passar de meio segundo. Tabela inteira: indeterminada, pois o servidor não informa avanço. Consulta inteira: linhas lidas, sem total. As três podem ser canceladas.
- **Resultado.** O alcance e o corte ficam escritos junto do número. Estouro ou dado não numérico é falha com ícone, sem valor parcial. Gravar o PNG avisa como a exportação.
- **Reaproveitar.** `BuildReadAllCommand` e filtros do ADR-057, leitura em fluxo da exportação, `IDiagramImageRenderer` como modelo do PNG, `AtomicFile` (C4). Eixo e dica saem do `MetricChart` para o componente comum C5, sem segunda cópia.

## Segurança

- Só leitura. O texto gerado passa pelo classificador, e os nomes de coluna vêm da lista lida do banco.
- Reexecutar exige uma única instrução de leitura (a regra da exportação), avisa que a consulta roda de novo e aceita cancelamento.
- Valores não vão para log, auditoria nem IA. O PNG só é gravado onde o usuário escolher.

## Consequências

- Projeto novo: entra na solution, em `ProductionAssemblies` e em `LayerDependencyTests`.
- Reexecutar pode dar números diferentes dos vistos na grade se os dados mudaram.
- Todo gráfico tem uma tabela equivalente, e a leitura não depende só da cor (rótulos e formas).
- Eixo, escala e dica do `MetricChart` viram peças comuns; a página de monitoramento não muda.

## Fora do escopo

Tabela dinâmica, colunas por expressão, painéis salvos, gráfico atualizado sozinho e agregação no servidor em NoSQL.

## Validação

- **PoC:** precisão de soma e média de decimais grandes em cada dialeto.
- **Pronto quando** o agregado do servidor bate com o local em cada conector do CI, inclusive com nulos e estouro; o corte aparece na tela; e o gráfico passa no aceite de teclado e leitor de tela pela tabela equivalente.
