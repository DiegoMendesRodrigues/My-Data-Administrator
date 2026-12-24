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

**Medição com o realce TextMate esperando o tokenizador (2026-12-21, Windows 11, build Release, `Avalonia.Headless` + Skia, janela 1000×700).** Mesmo método da tabela anterior, agora com o realce ligado e esperando o uso de CPU do processo ficar quieto (teto de 30 minutos, que nenhum caso atingiu: o maior levou 354 s; os valores abaixo são exatos, não limites inferiores). Benchmark reaproveitável: `tests/UI/UI.Smoke/LargeDocumentMeasurement.cs` (testes explícitos, fora da execução normal: `MyDataAdministrator.UI.Smoke.exe -explicit only`, com `MDA_MEASURE_OUT` e, se quiser, `MDA_MEASURE_CAP_S`). Texto de linhas de `SELECT` com comentário (~84 caracteres por linha).

| Documento | Realce | Definir texto + render | CPU do realce em segundo plano (tempo até terminar) | Digitar (média / máx.) | Rolagem (média) |
|---|---|---|---|---|---|
| 1 MB | desligado | 109 ms | 0 | 0,6 / 2,1 ms | 18 ms |
| 1 MB | ligado | 12 ms | **18,1 s** (17,8 s) | 0,4 / 1,8 ms | 14 ms |
| 5 MB | desligado | 166 ms | 0 | 2,6 / 3,5 ms | 19 ms |
| 5 MB | ligado | 48 ms | **87,9 s** (88,4 s) | 1,6 / 3,0 ms | 14 ms |
| 10 MB | desligado | 349 ms | 0 | 4,1 / 5,3 ms | 11 ms |
| 10 MB | ligado | 92 ms | **175,7 s** (176,1 s) | 3,1 / 4,4 ms | 19 ms |
| 20 MB | desligado | 619 ms | 0 | 6,5 / 8,3 ms | 6 ms |
| 20 MB | ligado | 233 ms | **353,8 s** (354,4 s) | 6,8 / 10,9 ms | 25 ms |
| 10 abas × 1 MB | ligado | 502 ms | 197,9 s de CPU em 21,9 s de relógio | — | — |
| 10 abas × 5 MB | ligado | 989 ms | 1.011,8 s de CPU em 112,0 s de relógio | — | — |

O realce roda em segundo plano e é linear: cerca de **17,6 s de um núcleo por MB** (18,1 / 87,9 / 175,7 / 353,8 s para 1 / 5 / 10 / 20 MB). Com várias abas ele usa vários núcleos ao mesmo tempo (10 × 5 MB: ~9 núcleos durante 112 s).

Memória (heap gerenciado) só com o realce desligado, pois as leituras com realce oscilaram com a coleta de lixo e continuam descartadas: 13 MB (1 MB), 30 MB (5 MB), 59 MB (10 MB), 118 MB (20 MB); 10 abas × 1 MB, 67 MB; 10 abas × 5 MB, 310 MB (cerca de 6 bytes por caractere).

**Linha única longa (sem quebras):** latência por tecla com o realce desligado, em duas rodadas (variação de 20% entre rodadas): 1 MB, 235 a 286 ms; 5 MB, 865 a 1.443 ms; heap de 450 MB (1 MB) e 2,1 a 5,2 GB (5 MB). Com realce ligado, 566 ms (1 MB) e 2.890 ms (5 MB); o tokenizador não percorre a linha única, mas o editor fica inutilizável. Curva por tamanho de linha (realce desligado, 10 teclas no meio da linha; o heap é o do editor aberto):

| Linha | Editor: tecla / heap | Editor com quebra: tecla / heap | `TextBox`: tecla / heap |
|---|---|---|---|
| 10 mil caracteres | 20 ms / 9 MB | 7 ms / 4 MB | 4 ms / 1 MB |
| 50 mil | 91 ms¹ / 23 MB | 22 ms / 9 MB | 13 ms / 2 MB |
| 100 mil | 43 ms / 63 MB | 48 ms / 3 MB | 30 ms / 1 MB |
| 250 mil | 81 ms / 125 MB | 103 ms / 8 MB | 57 ms / 6 MB |
| 500 mil | 171 ms / 245 MB | 164 ms / 12 MB | 112 ms / −² |
| 1 milhão | 300 ms / 497 MB | 284 ms / 30 MB | 214 ms / 8 MB |

¹ Ponto fora da curva (na repetição com a proteção ativa deu 40 ms). ² Leitura negativa por coleta de lixo.

A latência por tecla cresce de forma linear com o tamanho da linha (cerca de 0,25 a 0,3 ms por mil caracteres) em qualquer variante: a quebra visual e o `TextBox` não resolvem a latência, só a memória (quebra visual: 15 vezes menos). Não existe, portanto, um modo que mantenha a edição fluida de uma linha de centenas de milhares de caracteres.

**Leitura dos números:** abrir, digitar e rolar continuam rápidos em qualquer tamanho de documento com linhas normais; o custo do realce é CPU em segundo plano. A 5 MB isso é mais de um minuto e meio de um núcleo por documento aberto, a 10 MB passa de 3 minutos e a 20 MB de 5 minutos e meio, e com várias abas soma. O realce chega depois do que o usuário já leu, e dumps grandes ganham pouco com cores.

**Decisão implementada (1): realce.** Acima de **2 Mi caracteres** (`SqlEditorHost.DefaultHighlightLimit`, antes 5 Mi) o editor abre sem realce, com aviso; ao digitar ou colar além do limite o realce se desliga, e volta abaixo de 80% dele. Com 2 Mi o realce leva cerca de 35 s de um núcleo no pior caso (o valor anterior custaria ~88 s). Não há dobramento de código (folding) no produto, então nada a desligar nele. Teste: `SqlEditor_LargeDocument_OpensWithoutHighlightingAndKeepsTheText`.

**Decisão implementada (2): linha longa.** Quando uma linha passa de **100.000 caracteres** (`SqlEditorHost.DefaultLongLineLimit`; ~45 ms por tecla no editor, já o limiar em que a digitação deixa de parecer instantânea) o editor fica **somente leitura e com quebra de linha**, com aviso do tamanho da linha: o texto continua visível e pode ser executado, copiado e salvo, mas não editado. Vale ao abrir, ao colar e ao digitar além do limite; a edição volta quando a linha cai abaixo de 80% do limite, o que na prática exige trocar o texto inteiro ("Copiar para o editor" e abrir arquivo continuam funcionando, pois alteram o documento e não usam o teclado). Com a proteção ativa, a medição (edição programática, que ignora o somente leitura) deu 324 MB para 1 MB numa linha, contra 497 MB sem ela, bem acima dos 30 MB da quebra ligada desde o início: o consumo de memória ao abrir uma linha desse tamanho continua alto e é pendência. Teste: `SqlEditor_VeryLongLine_TurnsReadOnlyAndWrapped_AndComesBackWhenItShrinks`.

**Limites desta medição:** só Windows, headless (sem tela real nem GPU), máquina de desenvolvimento; os tempos de CPU do tokenizador mudam com o processador, e as medições de linha única variaram até 20% entre rodadas. Falta a medição em Linux e em máquina real com janela de verdade. Também não foram medidos o uso de CPU com a janela ativa durante a rolagem (só o tempo por salto) e linhas muito longas dentro de documentos com muitas linhas.

**Ação "Quebrar em linhas" (decidida em 2026-12-21).** O aviso da linha longa tem o botão **Quebrar em linhas**: o `ISqlLineBreaker` (`Engines/Sql/SqlLineBreaker.cs`) insere quebras de linha, com alvo de 2.000 caracteres por linha, só entre tokens do mesmo lexer do divisor de instruções: nunca dentro de string, identificador entre aspas, comentário ou operador (`<=`, `||`, `<>`), nem entre um prefixo e sua string (`E'..'`). A quebra só ocorre onde já havia espaço entre os tokens ou logo depois de vírgula ou terminador; `GO` e `DELIMITER` nunca vão para o começo de uma linha; onde a leitura de barra invertida é ambígua (MySQL, MariaDB) só valem os pontos em que as duas leituras concordam, e texto com aspas ou comentário sem fechar não é alterado. Com as linhas curtas o editor volta a ser editável. Se não houver ponto seguro (uma string de centenas de KB, por exemplo), o aviso diz isso e a linha continua como estava. Cinco milhões de caracteres numa linha são quebrados em menos de 1 s. Testes: `SqlLineBreakerTests` (8), `BreakLongLines_ReplacesTheTextThroughTheLineBreaker_AndReportsIt` e `SqlEditor_VeryLongLine_...`.

**Pendente:** repetir em Linux e em máquina real; o consumo de memória ao abrir uma linha de 1 MB (~324 MB) continua alto, e a ação de quebrar resolve o uso do editor, não esse custo de abrir.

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

**Atualização (2026-12-24):** vários cursores foram implementados (complemento do ADR-MDA-001). Conferir no aceite manual: teclas mortas e IME com vários cursores, e Alt+arrastar no Linux.
