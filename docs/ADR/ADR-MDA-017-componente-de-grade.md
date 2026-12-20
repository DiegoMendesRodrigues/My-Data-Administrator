# ADR-MDA-017 — Componente de grade de dados

| Campo | Valor |
|---|---|
| Status | Aprovado |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-030, RNF-MDA-007, RNF-MDA-009, RNF-MDA-014 |
| Substitui | — |

## Contexto

A grade de resultados era um controle simples de largura fixa, sem virtualização de colunas nem ordenação. A Fase 4 abre tabelas e views a partir do explorador, ordena e filtra no servidor e, depois, edita dados. É preciso um componente maduro, com licença compatível com Apache 2.0 e com acessibilidade verificável (RNF-MDA-009).

## Opções consideradas

1. **Grade própria.** Descartada: o custo de acessibilidade, seleção e edição é alto.
2. **`Avalonia.Controls.TreeDataGrid`.** A licença na versão 12 não foi confirmada.
3. **`Avalonia.Controls.DataGrid` (escolhida).** Pacote oficial, licença MIT confirmada na versão 12.1.2 (nuspec: `license type="expression" MIT`), depende de Avalonia 12.1.0 ou superior (o projeto usa 12.2.2), virtualiza linhas.

## Decisão

Opção 3, versão **12.1.2**, aprovada pelo responsável pelo produto. Ela já substitui a grade de resultados do editor na Sprint 17.

- **Isolamento:** o pacote entra só em `Presentation.Controls` (o Desktop apenas carrega o tema, `Themes/Fluent.xaml`). Um teste de arquitetura impede outros projetos de referenciá-lo. Os view models não o conhecem.
- **Colunas dinâmicas:** as colunas são `DataGridTemplateColumn` recriadas no code-behind quando o conjunto de colunas muda, com `FuncDataTemplate`, sem binding por reflexão. As linhas são imutáveis (`ResultRowViewModel`).
- **A grade guarda uma página:** o servidor pagina, ordena e filtra. Ordenar por cabeçalho dispara o comando do view model e cancela a ordenação em memória (`Sorting`), porque ordenar uma página só seria errado. Nos resultados do editor a ordenação por cabeçalho fica desligada.
- **Navegação de dados (RF-MDA-030):**
  - o SQL da página é gerado pelo conector (`IDataBrowseProvider`), pois citação de identificadores, `LIMIT`/`OFFSET FETCH` e prefixo de parâmetro dependem do dialeto e do driver; o texto nunca recebe valores, que seguem como parâmetros;
  - o filtro é estruturado (coluna, operador, valor, combinados por `AND`), sem `WHERE` livre: não há injeção nem classificação a refazer; `Contains` e `StartsWith` escapam `%`, `_` e o escape (`!`) com `ESCAPE` explícito;
  - com chave primária e sem ordenação do usuário, a paginação é por chave (`a > @k0 OR (a = @k0 AND b > @k1)`, que funciona nos seis dialetos), sem `OFFSET`; com outra ordenação, `OFFSET` com a chave como desempate; sem chave nem ordenação, a interface avisa que a ordem fica a cargo do servidor;
  - a leitura não passa pelo `ExecuteQueryUseCase`, para não encher o histórico de SQL (ADR-MDA-006) com uma entrada por página, mas mantém capacidade (`data.browse`), ciclo de vida da sessão, tempo limite, intenção somente leitura (no SQL Server a leitura é desfeita, ADR-MDA-011) e recusa texto que o classificador não reconheça como leitura. Leitura permitida não entra na auditoria (ADR-MDA-016).
- **Capacidade:** `data.browse` declarada como completa nos seis conectores.

## Consequências

- Acessibilidade: o `DataGrid` expõe `AutomationPeer`, mas o comportamento com NVDA e Orca, F6 entre regiões e o desempenho com 100 mil linhas virtualizadas **ainda precisam de verificação manual** e entram no aceite da fase; não se declara o RNF-MDA-009 atendido por este ADR.
- A edição de dados (ADR-MDA-018) usa o mesmo componente; células editáveis exigem colunas com modelo de edição, o que fica para a Sprint 19.
- A matriz de capacidades ganha a coluna `data.browse`.
