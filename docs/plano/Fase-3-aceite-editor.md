# Fase 3 — Evidências de aceite do editor SQL

Registro da Sprint 15 (ADR-MDA-001, seção Validação; RNF-MDA-001, RNF-MDA-009). Cada item diz o que foi medido ou testado, onde e com que limite. O que depende de máquina, leitor de tela ou método de entrada reais fica como **pendente** até alguém executar o roteiro; nada aqui é presumido.

## 1. Documentos grandes (RNF-MDA-001)

**Medição (2026-12-20, Windows 11, build Release, `Avalonia.Headless` + Skia, viewport 800×600, realce TextMate ligado).** Texto de linhas de `SELECT` com comentário, definido de uma vez no `AvaloniaEditDocument` e depois 20 teclas digitadas:

| Tamanho | Definir texto + primeira renderização | Por tecla digitada | Heap a mais |
|---|---|---|---|
| 1 MB | 194–248 ms | menos de 1 ms | 9–16 MB |
| 5 MB | 255–264 ms | menos de 1 ms | 35–42 MB |
| 10 MB | 426–517 ms | menos de 1 ms | 70–76 MB |
| 20 MB | 205–741 ms | até 5 ms | 140–146 MB |

**Limites da medição:** o ambiente headless desenha uma janela pequena e não espera o termo do tokenizador TextMate, que roda em segundo plano; portanto o custo de CPU e de memória do realce sobre o documento inteiro **não foi medido**. A memória cresce cerca de 7 bytes por caractere só com o texto. Rolagem, abertura com 10 abas e linhas muito longas (uma única linha de vários MB) **não foram medidas**.

**Decisão implementada:** acima de 5 Mi caracteres (`SqlEditorHost.DefaultHighlightLimit`) o editor abre sem realce, com aviso; ao digitar ou colar além do limite o realce se desliga, e volta abaixo de 80% dele. Não há dobramento de código (folding) no produto, então nada a desligar nele. O valor é um palpite conservador a rever com a medição em máquina real (item pendente abaixo). Teste: `SqlEditor_LargeDocument_OpensWithoutHighlightingAndKeepsTheText`.

**Pendente:** medir em máquina real (Windows e Linux) abertura, digitação, rolagem, CPU em segundo plano e memória com 1 e 10 abas e documentos de 10 e 20 MB; ajustar o limite com os números.

## 2. IME preedit (AvaloniaEdit #524)

**Pendente.** Exige ibus e fcitx em Linux e o IME do Windows; não há automação no CI. Registrar aqui, por método de entrada, se o texto em composição aparece no cursor e se confirma sem perder caracteres.

## 3. Roteiro manual do ADR-001

**Pendente** (VMs e leitores de tela): Orca e NVDA; ibus e fcitx; teclas mortas e `! @ # $ %` em US e ABNT2; escala 125% e 150%; temas claro e escuro; sobreposição de menus e diálogos.

## 4. Decisão de acessibilidade (RNF-MDA-009)

**Decidido (2026-12-21): manter o AvaloniaEdit**, registrado no ADR-MDA-001 (seção "Decisão de acessibilidade"). A decisão não torna o RNF-MDA-009 atendido: o editor lê o texto inteiro, mas não expõe linha, caractere e seleção a NVDA e Orca (limitação do Avalonia 12.2.2, ver [Fase-3-gate-acessibilidade.md](Fase-3-gate-acessibilidade.md)), e isso fica como limitação conhecida da primeira versão. A contingência CodeMirror 6 em WebView (ADR-MDA-014) continua disponível se o Avalonia não entregar o suporte a texto ou a limitação se mostrar inaceitável. Os resultados do roteiro com NVDA e Orca, quando executados, entram nesta seção.

## 5. Matriz Linux

**Pendente.** Uma distro por família (Debian 12/13, Ubuntu 24.04, Fedora), em X11 e Wayland/XWayland; Mint, Pop!_OS, Zorin e MX por herança do Ubuntu e do Debian.

## 6. Multicursor

**Limitação conhecida (decisão do responsável pelo produto, 2026-12-21).** A investigação de múltiplos cursores tinha prazo fixo e não bloqueava a saída da fase; como não coube, fica registrada como limitação conhecida: o editor funciona com um cursor e uma seleção. Não há critério de aceite nem trabalho planejado para o multicursor; pode ser reavaliado depois, se houver demanda.
