# ADR-MDA-001 — Componente do editor SQL e integração com o Avalonia

| Campo | Valor |
|---|---|
| Status | Aprovado |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-020, RF-MDA-021, RF-MDA-022, RF-MDA-023, RF-MDA-025, RF-MDA-026, RNF-MDA-001, RNF-MDA-005, RNF-MDA-006, RNF-MDA-009, RNF-MDA-014, RNF-MDA-015, CA-MDA-004 |
| Substitui | — |

## Contexto

A Fase 3 (EFT §25) entrega o editor SQL profissional. Hoje o editor é um `TextBox` (Ctrl+Enter/F5). A EFT §6.4 e §21.1 lista como baseline "Monaco ou CodeMirror 6"; a EAS §23 exige as PoCs POC-01 (Avalonia 12 + editor) e POC-07 (WebView e distribuição Linux) antes de congelar a escolha, e a EAS §27 proíbe decidir por suposição silenciosa. Este ADR registra as opções, a PoC e a decisão do responsável pelo produto de adotar o AvaloniaEdit, que exigiu a revisão da EFT (1.2) por contradizer a baseline "Monaco ou CodeMirror 6" da versão 1.1.

Fatos levantados em 2026-12-19 (fontes: documentação do Avalonia, NuGet, GitHub e repositórios de pacotes das distros; os itens marcados como incertos devem ser confirmados na PoC):

- O `Avalonia.Controls.WebView` (12.1.x, MIT) usa o WebView2 no Windows. No Linux há dois motores: **WPE WebKit** (renderização offscreen, sem X11 nem GTK, sem problema de sobreposição) e, como fallback, **WebKitGTK 4.1**, que exige o backend X11 do GDK (XWayland em sessões Wayland).
- O WPE 2.0 existe nos repositórios do Debian 13 (e provavelmente do MX Linux), mas não no Debian 12, no Ubuntu 24.04 (e, por herança, Mint, Pop!_OS e Zorin) nem nos repositórios oficiais do Fedora. Nessas distros o editor em WebView depende do XWayland.
- O Wayland nativo do Avalonia (`UseWayland()`, 12.1) é experimental e opcional; hoje o MDA roda via X11/XWayland com qualquer editor.
- Issues abertas do WebView relevantes para SQL: símbolos de Shift não digitados no modo WPE (#79), Tab que não devolve o foco (#76), risco de deadlock no adaptador GTK (#117). Não há documentação sobre IME nem sobre a ponte de acessibilidade (AT-SPI/Orca) no WPE. **[incerto]**
- O AvaloniaEdit 12 (MIT) é um controle Avalonia puro, sem dependência nativa, com completion, folding, busca com regex, seleção retangular e realce por TextMate. Lacunas: nenhum AutomationPeer (leitores de tela não o leem, AvaloniaEdit #541), IME preedit (#524), multicursor e travamento com arquivos acima de cerca de 12 MB no Linux (#547).
- Bindings de CEF (CefGlue): o suporte ao Avalonia 12 está em PR aberto e não integrado; a branch principal usa Chromium de 2023.

## Opções consideradas

1. **CodeMirror 6 (MIT) no `Avalonia.Controls.WebView`.** Pacote pequeno, modular, sem web workers, contenteditable nativo (bom para leitores de tela no navegador). Aderente à EFT. Contras: depende de motor web nativo; no Linux, X11 na maioria das distros-alvo; não roda em testes headless; traz Node/npm para a cadeia de build.
2. **Monaco (MIT) no `Avalonia.Controls.WebView`.** Multicursor, minimap e diff prontos. Contras: as mesmas dependências da opção 1, pacote de vários MB e web workers (exigem esquema próprio ou host virtual); suporte oficial voltado a Chromium, a validar no WebKit.
3. **AvaloniaEdit 12 + TextMate.** Nativo, funciona em X11 e Wayland, deve funcionar no `Avalonia.Headless` **[incerto]**, sem Node. Contras: lacunas de acessibilidade, IME e multicursor, que caberiam ao projeto; **desvio da EFT §6.4/§21.1**, que cita só Monaco ou CodeMirror 6. Adotá-lo exige revisão da EFT (v1.2) aprovada pelo responsável pelo produto; um ADR não a contradiz sozinho.
4. **CEF com renderização offscreen.** Roda Monaco ou CodeMirror sem X11, mas traz Chromium embutido (dezenas a centenas de MB), binding sem suporte integrado ao Avalonia 12 e a responsabilidade pelas atualizações de segurança do Chromium. **Fora da PoC**; só volta a ser candidato se as opções 1 e 3 falharem.
5. **Editor próprio sobre o Avalonia.** Esforço sem justificativa para o produto. Descartada.

## Decisão

**AvaloniaEdit 12 + TextMate**, por decisão do responsável pelo produto em 2026-12-19, registrada na EFT 1.2 (§6.4, §9, §14, §21 e §27). A decisão foi tomada **sem a PoC no Linux**: os testes em X11 e Wayland, com leitor de tela, IME e teclado, não foram executados e passam a ser critérios de aceite do editor (seção Validação), não condição prévia.

Motivos: o AvaloniaEdit não prende o aplicativo ao X11 nas distros-alvo baseadas em Ubuntu e no Fedora (o WPE, que dispensa o X11, só existe no Debian 13 e no MX Linux), mantém os testes headless, não traz motor web nativo nem Node para a cadeia de build e deixa as lacunas como código C# sob controle do projeto.

**Riscos assumidos** (do levantamento de 2026-12-19, ainda não validados na PoC):
- **Acessibilidade:** o AvaloniaEdit não tem AutomationPeer; leitores de tela não o leem (AvaloniaEdit #541). O projeto implementa o peer (no repositório ou por contribuição/fork). O RNF-MDA-009 segue valendo e é critério de aceite.
- **IME preedit** (AvaloniaEdit #524), **múltiplos cursores** (só há seleção retangular) e **documentos grandes** (relato de travamento acima de cerca de 12 MB no Linux, #547): tratados na Fase 3 com testes de aceite.

**Contingência:** CodeMirror 6 no `Avalonia.Controls.WebView` (a PoC-01 já tem esse candidato). Volta a ser considerado, por novo ADR que substitua este, se o AvaloniaEdit não atingir os critérios de aceite, em especial o de acessibilidade. Monaco só entra se o CodeMirror 6 reprovar por razão específica. CEF e editor próprio seguem descartados.

### Regras de desenho (valem também para a contingência)

- O editor é só a superfície (EAS §9.1). Completion, diagnósticos, dialetos e classificação ficam em .NET, atrás de um contrato agnóstico ao componente (parser e LSP por dialeto são do ADR-MDA-008). Os view models não conhecem WebView, JavaScript nem AvaloniaEdit.
- Entra um adaptador de editor simples (`TextBox`) para testes headless e para o caso de falha do componente.
- O texto do documento é espelhado no .NET; a falha do componente (por exemplo, `ProcessFailed` do WebView2) recria o editor sem perder texto nem derrubar o aplicativo (RNF-MDA-005).
- Se a contingência em WebView for acionada: assets embutidos servidos por esquema próprio, CSP restrita, zero rede (RNF-MDA-004), navegação externa e `window.open` bloqueados, DevTools desligado em Release, ponte por mensagens JSON tipadas e versionadas que rejeita mensagens desconhecidas, pacote JS reconstruído por job de CI (com `package-lock.json`) e npm registrado em `THIRD-PARTY-NOTICES.md`.
- Nenhum pacote do editor entra em `Directory.Packages.props` antes da aprovação.
- A política de adoção do Wayland nativo (`UseWayland()`) afeta o aplicativo inteiro e fica para ADR próprio, curto.

## Consequências

- A Fase 3 pode planejar o editor (plano em `docs/plano/`); a primeira entrega deve incluir o protótipo do AutomationPeer e os testes de leitor de tela, porque é o maior risco assumido.
- O projeto assume o AutomationPeer, o IME preedit, o multicursor e o tratamento de arquivos grandes (no próprio projeto ou por contribuição/fork do AvaloniaEdit).
- Nenhum pacote do editor entra em `Directory.Packages.props` antes da aprovação deste ADR; `Avalonia.AvaloniaEdit` e `AvaloniaEdit.TextMate` (MIT) entram com linha em `THIRD-PARTY-NOTICES.md`.
- Sem Node nem WebView na cadeia de build do produto; o adaptador `TextBox` continua útil só como degradação em falha do componente.
- **Implementação (Sprint 12):** o `SqlEditorAutomationPeer` é mínimo (papel, nome e valor, no mesmo nível do `TextBox` do Avalonia 12.2.2) e fica no `SqlTextArea`, o elemento que recebe o foco; linha, caractere e seleção esperam o Avalonia (ver `docs/plano/Fase-3-gate-acessibilidade.md`). A degradação tem dois níveis: sem realce (a biblioteca nativa do Oniguruma não carregou) e `TextBox` sobre o mesmo documento. Subclasses dos controles do AvaloniaEdit precisam de `StyleKeyOverride`, senão perdem o tema.
- A EAS §9.3 e o DADS (linhas sobre Monaco/CodeMirror) ainda descrevem a escolha como pendente; pela ordem EFT > EAS > DADS e por este ADR, vale a EFT 1.2. Atualizá-los fica como ajuste de documentação.

## Validação

Resultados da PoC-01 em `poc/POC-01-editor/` (fora da solution; só Windows até agora: AvaloniaEdit abre em ~170 ms e carrega 10 MiB em ~1,8 s, comparável ao CodeMirror 6/WebView2). Os critérios abaixo viram **critérios de aceite do editor na Fase 3** e devem ser executados antes da release. A PoC usa um só host e uma só ponte, com `Directory.Build.props` e `Directory.Packages.props` próprios (sem alterar o CPM nem os lock files), e pode ser reaproveitada para a contingência. Critérios eliminatórios, em X11 e Wayland (e, para o AvaloniaEdit, também com `UseWayland()`), nas distros-alvo:

- Orca e NVDA leem linha, caractere e seleção (RNF-MDA-009); para o AvaloniaEdit, com protótipo de AutomationPeer.
- IME (ibus e fcitx) e teclas mortas; digitar `! @ # $ %` em layouts US e ABNT2.
- Atalhos do aplicativo (Ctrl+Enter, F5, Ctrl+Tab, Ctrl+W) e Tab/Shift+Tab sem prender o foco; área de transferência.
- Autocomplete com metadados (RF-MDA-021), realce por dialeto (RF-MDA-020), execução de seleção ou instrução (RF-MDA-022).
- Sobreposição de menus e diálogos; DPI de 125% e 150%; temas claro e escuro.
- Documento de 10 a 20 MB: abertura, digitação e rolagem; memória com 1 e 10 abas; tempo até o editor ficar pronto.
- Smoke test headless e tamanho do pacote; recuperação da falha do componente.

Os resultados entram nesta seção e alimentam as metas da EFT §12.3. Itens com leitor de tela, IME e VMs Linux são manuais e não rodam no CI.

### Decisão de acessibilidade (2026-12-21): manter o AvaloniaEdit

O responsável pelo produto decidiu **manter o AvaloniaEdit** como editor, sem acionar a contingência (CodeMirror 6 em `Avalonia.Controls.WebView`). Estado da acessibilidade que esta decisão aceita, registrado para não ser lido como requisito atendido:

- Pela leitura do código do Avalonia 12.2.2 (`docs/plano/Fase-3-gate-acessibilidade.md`), nenhuma plataforma expõe caret e seleção de um controle de texto aos leitores de tela, e isso vale também para o `TextBox`; o `SqlEditorAutomationPeer` expõe papel, nome e valor (o texto inteiro) e nada além, porque a limitação está na camada interna do Avalonia.
- **O RNF-MDA-009 não está plenamente atendido** para leitura de linha, caractere e seleção com NVDA e Orca. É uma limitação conhecida e aceita da primeira versão, não um critério cumprido. Não declare o RNF-MDA-009 atendido por causa desta decisão.
- A contingência continua disponível: se o Avalonia não entregar um `ITextProvider` público e o handler AT-SPI com caret e seleção (AvaloniaUI/Avalonia#22168 e #22178), ou se a limitação se mostrar inaceitável para usuários de leitor de tela, a troca por CodeMirror 6 em WebView exige um novo ADR (ADR-MDA-014) e nova revisão da EFT §6.4. A frente de contribuição ao Avalonia segue em aberto, sem prazo.
- Os demais critérios da seção acima (IME, teclas mortas, escalas, temas, matriz Linux, documentos grandes) seguem como aceite manual da Fase 3; múltiplos cursores são limitação conhecida.

**Aprovação:** aprovado em 2026-12-20 pelo merge do PR #14, que registra a EFT 1.2 e este ADR. A validação no Linux e os testes de acessibilidade seguem como critérios de aceite da Fase 3.

## Complemento (24/12/2026): vários cursores

A limitação de um só cursor deixou de valer. O AvaloniaEdit continua com um cursor; os outros são do aplicativo (`Editor/MultiCaret.cs`):

- `Ctrl+Shift+D` seleciona a palavra e acrescenta a próxima ocorrência; `Ctrl+Shift+L` marca todas; `Ctrl+Alt+clique` acrescenta um cursor; `Esc` volta a um. `Ctrl+D` segue apagando a linha.
- A seleção em coluna é a do próprio editor (`Alt+arrastar`, `Alt+Shift+setas`).
- Digitar, apagar, Enter, Tab, setas, Home, End, copiar, recortar e colar valem para todos, num só passo de desfazer. Ao colar, se houver uma linha por cursor, cada um recebe a sua.
- Até 500 cursores. Autocomplete e modelos de código ficam desligados com mais de um.
- Qualquer outra alteração do texto ou movimento do cursor principal volta a um cursor, para nenhuma posição apontar para texto que mudou.

Pendente no aceite manual: teclas mortas e IME com vários cursores, e `Alt+arrastar` no Linux (há gerenciadores de janela que movem a janela com Alt).
