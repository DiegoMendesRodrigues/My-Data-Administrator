# ADR-MDA-001 — Componente do editor SQL e integração com o Avalonia

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-020, RF-MDA-021, RF-MDA-022, RF-MDA-023, RF-MDA-025, RF-MDA-026, RNF-MDA-001, RNF-MDA-005, RNF-MDA-006, RNF-MDA-009, RNF-MDA-014, RNF-MDA-015, CA-MDA-004 |
| Substitui | — |

## Contexto

A Fase 3 (EFT §25) entrega o editor SQL profissional. Hoje o editor é um `TextBox` (Ctrl+Enter/F5). A EFT §6.4 e §21.1 lista como baseline "Monaco ou CodeMirror 6"; a EAS §23 exige as PoCs POC-01 (Avalonia 12 + editor) e POC-07 (WebView e distribuição Linux) antes de congelar a escolha, e a EAS §27 proíbe decidir por suposição silenciosa. Este ADR registra as opções e a PoC; **a decisão final fica pendente dos dados da PoC**.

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

**Pendente da PoC-01.** Candidatos e ordem de preferência provisória (revisável):

1. **AvaloniaEdit 12** como favorito, por não prender o aplicativo ao X11 nas distros-alvo, manter os testes headless e deixar as lacunas como código C# sob controle do projeto.
2. **CodeMirror 6 no `Avalonia.Controls.WebView`** como comparação (e como escolha se o AvaloniaEdit reprovar nos critérios eliminatórios, o que também evitaria alterar a EFT).

Monaco só entra se o CodeMirror 6 reprovar por razão específica (multicursor, documentos grandes). A decisão final e a aprovação deste ADR dependem dos dados da PoC; se o AvaloniaEdit vencer, o ADR registra o desvio e depende de revisão prévia da EFT.

### Regras que valem para qualquer opção

- O editor é só a superfície (EAS §9.1). Completion, diagnósticos, dialetos e classificação ficam em .NET, atrás de um contrato agnóstico ao componente (parser e LSP por dialeto são do ADR-MDA-008). Os view models não conhecem WebView, JavaScript nem AvaloniaEdit.
- Entra um adaptador de editor simples (`TextBox`) para testes headless e para o caso de falha do componente.
- O texto do documento é espelhado no .NET; a falha do componente (por exemplo, `ProcessFailed` do WebView2) recria o editor sem perder texto nem derrubar o aplicativo (RNF-MDA-005).
- Se a escolha for WebView: assets embutidos servidos por esquema próprio, CSP restrita, zero rede (RNF-MDA-004), navegação externa e `window.open` bloqueados, DevTools desligado em Release, ponte por mensagens JSON tipadas e versionadas que rejeita mensagens desconhecidas, pacote JS reconstruído por job de CI (com `package-lock.json`) e npm registrado em `THIRD-PARTY-NOTICES.md`.
- Nenhum pacote do editor entra em `Directory.Packages.props` antes da aprovação.
- A política de adoção do Wayland nativo (`UseWayland()`) afeta o aplicativo inteiro e fica para ADR próprio, curto.

## Consequências

- A Fase 3 só começa o editor depois da aprovação; o plano em `docs/plano/` depende dela.
- Se a PoC reprovar o WebView e o AvaloniaEdit, a EFT §21.1 precisa de revisão pelo responsável pelo produto.
- Se o AvaloniaEdit vencer, o projeto assume o AutomationPeer, o IME preedit e o multicursor (no próprio projeto ou por contribuição/fork) e o tratamento de arquivos grandes.
- Se o WebView vencer, as dependências de pacote (WebKitGTK ou WPE, libsoup 3) entram nos pacotes DEB e RPM e a aceitação do XWayland se registra no ADR-MDA-007 e na POC-07.

## Validação

PoC em `poc/POC-01-editor/`, fora da solution (com `Directory.Build.props` e `Directory.Packages.props` próprios, sem alterar o CPM nem os lock files), com um host e uma ponte únicos e a troca do componente. Critérios eliminatórios, em X11 e Wayland (e, para o AvaloniaEdit, também com `UseWayland()`), nas distros-alvo:

- Orca e NVDA leem linha, caractere e seleção (RNF-MDA-009); para o AvaloniaEdit, com protótipo de AutomationPeer.
- IME (ibus e fcitx) e teclas mortas; digitar `! @ # $ %` em layouts US e ABNT2.
- Atalhos do aplicativo (Ctrl+Enter, F5, Ctrl+Tab, Ctrl+W) e Tab/Shift+Tab sem prender o foco; área de transferência.
- Autocomplete com metadados (RF-MDA-021), realce por dialeto (RF-MDA-020), execução de seleção ou instrução (RF-MDA-022).
- Sobreposição de menus e diálogos; DPI de 125% e 150%; temas claro e escuro.
- Documento de 10 a 20 MB: abertura, digitação e rolagem; memória com 1 e 10 abas; tempo até o editor ficar pronto.
- Smoke test headless e tamanho do pacote; recuperação da falha do componente.

Os resultados entram nesta seção e alimentam as metas da EFT §12.3. Itens com leitor de tela, IME e VMs Linux são manuais e não rodam no CI.

**Aprovação:** pendente.
