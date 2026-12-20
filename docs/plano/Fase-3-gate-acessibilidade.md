# Fase 3, Sprint 11 (A) — Gate de acessibilidade: leitura do código do Avalonia

Registro da primeira etapa do gate do [plano da Fase 3](Fase-3-editor-sql.md): ler o código do Avalonia para saber se um `AutomationPeer` próprio para o AvaloniaEdit consegue expor linha, caractere e seleção a leitores de tela (RNF-MDA-009, ADR-MDA-001).

**Método:** leitura do código-fonte da tag `12.2.2` do repositório `AvaloniaUI/Avalonia` (a versão que o projeto usa; commit `544998e`), das issues e dos PRs relacionados. Nenhum leitor de tela foi executado: o que está abaixo é leitura de código, não medição. Data: 2026-12-20.

## Conclusão

**A hipótese do plano se confirma, e vale também para o `TextBox` do próprio Avalonia.** Na 12.2.2, nenhuma plataforma expõe o caret nem a seleção de um controle de texto aos leitores de tela, e um peer escrito pelo MDA não consegue mudar isso, porque o que decide é código interno do Avalonia que só enxerga o `IValueProvider`.

## O que o código mostra

**Provedores públicos** (`Avalonia.Automation.Provider`): `IValueProvider`, `IRangeValueProvider`, `IScrollProvider`, `ISelectionProvider`, `ISelectionItemProvider`, `IToggleProvider`, `IInvokeProvider`, `IExpandCollapseProvider`. **Não há `ITextProvider` nem `ITextRangeProvider`.**

**`TextBoxAutomationPeer`:** implementa só `IValueProvider` (`Value` e `SetValue`). É a referência: o `TextBox` não expõe caret nem seleção por automação.

**Linux (AT-SPI)**, `AtSpiNode.cs` e `Handlers/AtSpiTextHandler.cs`:
- A interface `Text` é exposta para todo peer que tem `IValueProvider` (e não `IRangeValueProvider`); a `EditableText`, quando `IsReadOnly` é falso.
- O handler é `internal` e tira todo o texto de `IValueProvider.Value`.
- `CaretOffset` devolve sempre `0`. `GetNSelections` devolve `0`, `GetSelection` devolve `(0, 0)`, `SetCaretOffset` devolve `false`.
- Granularidades de linha, frase e parágrafo devolvem o texto inteiro. As extensões de caracteres e de intervalos devolvem zeros.
- Consequência: o Orca recebe o texto completo e não sabe onde está o cursor nem o que está selecionado.

**Windows (UI Automation)**, `AutomationNode.cs`: `GetPatternProvider` mapeia só `ExpandCollapse`, `Invoke`, `RangeValue`, `Scroll`, `ScrollItem`, `Selection`, `SelectionItem`, `Toggle` e `Value`. **Não há `UiaPatternId.Text`.** As interfaces `ITextProvider` e `ITextRangeProvider` existem apenas como interop interno (`Avalonia.Win32.Automation/Interop`), sem uso. Consequência: o NVDA lê o valor inteiro ao focar e não acompanha caret nem seleção por UIA.

**AvaloniaEdit:** nenhum `AutomationPeer` no repositório (busca de código sem resultados); a issue AvaloniaUI/AvaloniaEdit#541 ("Screen Reader Can't access") segue aberta.

## Trabalho em andamento no Avalonia (não está na 12.2.2)

- **AvaloniaUI/Avalonia#21988** — "Implement UIA TextPattern for TextBox on Windows": adicionava `ITextProvider`/`ITextRangeProvider` públicos e eventos de seleção e de texto. **Foi fechado sem merge.**
- **AvaloniaUI/Avalonia#22168** — "Structured text input: a shared text contract for IME and accessibility": proposta aberta de contrato de texto compartilhado entre IME e acessibilidade.
- **AvaloniaUI/Avalonia#22178** — PR aberto que adiciona `ITextNavigation` (parte do #22168).
- O Orca também tem problemas em aberto no AT-SPI do Avalonia (#23188, foco; #23248, nomes dos peers), independentes do texto.

Nada disso está numa versão publicada; a data e o conteúdo de uma eventual versão com texto acessível são desconhecidos.

## O que isso significa para o gate

- Um `SqlEditorAutomationPeer` no MDA **não alcança** linha, caractere e seleção em nenhuma das duas plataformas: a limitação está na camada interna do Avalonia. O caso "o próprio `TextBox` é limitado" do gate do plano é o que ocorre, então o AvaloniaEdit não pode cumprir o critério do ADR-001 ("Orca e NVDA leem linha, caractere e seleção") com a API pública da 12.2.2, e o resultado não depende de habilidade de implementação.
- Não confirmei por teste se o NVDA ou o Orca têm algum comportamento de contorno com o `TextBox` (por exemplo, rastreio do caret do sistema). A medição de referência com o `TextBox` no NVDA e no Orca continua útil para saber o ponto de partida real.
- Segundo o gate do plano, o próximo passo é rodar o mesmo roteiro no candidato **CodeMirror 6 em `Avalonia.Controls.WebView`**, em que a árvore de acessibilidade do conteúdo web vem do próprio motor (WebView2 no Windows; WebKitGTK ou WPE no Linux), não do Avalonia. No Linux isso é incerto, e o ADR-001 já o marca como risco (WPE offscreen, X11 no WebKitGTK).

## Opções para a decisão do responsável pelo produto

1. **Testar a contingência (CodeMirror 6 + WebView) com NVDA e Orca**, como o gate prevê. Se passar, ADR-MDA-014 substitui o ADR-001 e a EFT §6.4 é revisada de novo. É o caminho de maior custo de reversão (a EFT 1.2 acabou de adotar o AvaloniaEdit) e traz de volta o WebView e a dependência do X11 em parte das distros.
2. **Contribuir com o Avalonia** o `ITextProvider` público e o handler de AT-SPI com caret e seleção (retomando a ideia do #21988 e alinhando-se ao #22168/#22178), mantendo o AvaloniaEdit. O prazo depende de terceiros; até lá o editor não atende o RNF-MDA-009 em leitores de tela.
3. **Aceitar a limitação por ora**, com decisão registrada em ADR, documentando que o editor lê o texto inteiro mas não acompanha o cursor, e tratando isso como pendência de acessibilidade da primeira versão. Exige decisão explícita porque o RNF-MDA-009 é critério de aceite.
4. **Combinar:** seguir a Fase 3 com o AvaloniaEdit nas Sprints 12 a 14 (nada do que elas entregam depende do resultado, só o controle em `Presentation.Controls`), enquanto a contribuição ao Avalonia e o teste do CodeMirror 6 acontecem em paralelo, e decidir antes da Sprint 15 (aceite).

## Decisão (2026-12-20): opção 4, combinar

O responsável pelo produto escolheu a opção 4. Em consequência:

- As **Sprints 12 a 14** seguem com o AvaloniaEdit. Nada do que entregam (editor no produto, `Engines/Sql`, abas, arquivos, rascunhos, interface do histórico) depende do resultado do gate; só o controle em `Presentation.Controls` seria afetado por uma troca.
- **Em paralelo**, duas frentes sem prazo de entrega nas sprints: (a) contribuição ao Avalonia, para um `ITextProvider` público e um handler de AT-SPI com caret e seleção, retomando a ideia do #21988 e alinhada ao #22168 e #22178; (b) o teste do CodeMirror 6 em `Avalonia.Controls.WebView` com NVDA e Orca, mais a medição de referência com o `TextBox`.
- **Decisão final antes da Sprint 15 (aceite):** com os dados das duas frentes, o responsável pelo produto escolhe entre manter o AvaloniaEdit (e registrar o estado da acessibilidade), substituir o ADR-001 por um ADR-MDA-014 com a contingência em WebView (nova revisão da EFT §6.4) ou aceitar a limitação em ADR. Até lá, nenhuma decisão de acessibilidade é dada como fechada.
- A Sprint 15 não encerra a fase sem essa decisão registrada, porque o RNF-MDA-009 é critério de aceite.

## Teste de referência que ainda falta

Rodar com o `TextBox` do Avalonia, no Windows 11 (NVDA e Narrador) e no Ubuntu/Fedora (Orca): ler linha, caractere e seleção, e eco de digitação. É o roteiro manual da Sprint 11 (A); a PoC (`poc/POC-01-editor`) pode ganhar um `TextBox` de controle para isso.
