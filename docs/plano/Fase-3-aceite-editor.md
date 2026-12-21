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

**Medição com o realce TextMate esperando o tokenizador (2026-12-21, Windows 11, build Release, `Avalonia.Headless` + Skia, janela 1000×700).** Mesmo método, agora com o realce ligado e esperando o uso de CPU do processo ficar quieto (teto de 180 s). Benchmark reaproveitável: `tests/UI/UI.Smoke/LargeDocumentMeasurement.cs` (teste explícito: `MyDataAdministrator.UI.Smoke.exe -explicit only`, com `MDA_MEASURE_OUT`). Texto de linhas de `SELECT` com comentário (~84 caracteres por linha).

| Documento | Realce | Definir texto + render | CPU do realce em segundo plano | Digitar (média / máx.) | Rolagem (média) |
|---|---|---|---|---|---|
| 1 MB | desligado | 105 ms | 0 | 0,6 / 2,1 ms | 20 ms |
| 1 MB | ligado | 30 ms | **19,6 s** (1 núcleo ocupado ~19 s) | 0,5 / 2,3 ms | 16 ms |
| 5 MB | desligado | 152 ms | 0 | 2,9 / 3,9 ms | 21 ms |
| 5 MB | ligado | 58 ms | **94,5 s** | 1,7 / 3,3 ms | 20 ms |
| 10 MB | desligado | 406 ms | 0 | 3,6 / 4,9 ms | 12 ms |
| 10 MB | ligado | 111 ms | **> 180 s** (não terminou) | 4,2 / 7,3 ms | 24 ms |
| 20 MB | desligado | 645 ms | 0 | 6,8 / 10,0 ms | 9 ms |
| 20 MB | ligado | 186 ms | **> 180 s** (não terminou) | 8,2 / 14,8 ms | 79 ms |
| 10 abas × 1 MB | ligado | 761 ms | 285 s | — | — |
| 10 abas × 5 MB | ligado | 1.120 ms | > 1.456 s (esperou 161 s de relógio) | — | — |

Memória (heap gerenciado) só com o realce desligado, pois as leituras com realce oscilaram com a coleta de lixo e foram descartadas: 13 MB (1 MB), 30 MB (5 MB), 59 MB (10 MB), 118 MB (20 MB); 10 abas × 1 MB, 67 MB; 10 abas × 5 MB, 278 MB (cerca de 6 bytes por caractere).

**Linha única longa (sem quebras):** é o pior caso, e independe do realce. 1 MB: digitar leva **235 ms** por tecla (realce desligado) e 318 ms (ligado); 5 MB: **865 ms** e 1.866 ms; o heap sobe a 453 MB (1 MB) e **5,2 GB (5 MB)** com realce desligado. O tokenizador não percorre a linha única (CPU em segundo plano ~0), mas o editor fica inutilizável.

**Leitura dos números:** abrir, digitar e rolar continuam rápidos em qualquer tamanho; o custo do realce é CPU em segundo plano, cerca de **20 s de um núcleo por MB**, linear. A 5 MB isso é mais de um minuto e meio de um núcleo ocupado por documento aberto, e com várias abas soma (10 × 1 MB: ~285 s); a 10 MB o realce nem termina em 3 minutos. O realce chega depois do que o usuário já leu, e dumps grandes ganham pouco com cores.

**Decisão implementada:** acima de **2 Mi caracteres** (`SqlEditorHost.DefaultHighlightLimit`, antes 5 Mi) o editor abre sem realce, com aviso; ao digitar ou colar além do limite o realce se desliga, e volta abaixo de 80% dele. Com 2 Mi o realce leva cerca de 40 s de um núcleo no pior caso, o que é tolerável; o valor anterior (5 Mi) custaria ~95 s. Não há dobramento de código (folding) no produto, então nada a desligar nele. Teste: `SqlEditor_LargeDocument_OpensWithoutHighlightingAndKeepsTheText`.

**Limites desta medição:** só Windows, headless (sem tela real nem GPU), máquina de desenvolvimento; os tempos de CPU do tokenizador mudam com o processador. 10 e 20 MB com realce e 10 abas × 5 MB atingiram o teto de espera, então os valores são limites inferiores. Falta a medição em Linux e em máquina real com janela de verdade.

**Pendente (achado novo):** linha única muito longa. O editor degrada a partir de ~1 MB numa só linha (235 ms por tecla, memória de GB em 5 MB), mesmo sem realce; é preciso decidir uma proteção (por exemplo, aviso e modo somente leitura ou quebra visual acima de um tamanho de linha) e medir de novo. Medir também em Linux.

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
