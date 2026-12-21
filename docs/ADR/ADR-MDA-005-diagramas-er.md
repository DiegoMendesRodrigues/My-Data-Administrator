# ADR-MDA-005 — Diagramas e modelagem visual

| Campo | Valor |
|---|---|
| Status | Aprovado (PoC feita na Sprint 32, com a Fase 5 autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-040 (diagramas, EFT §5.7), RNF-MDA-009, RNF-MDA-014 |

## Contexto

A Fase 5 precisa de um diagrama ER (notação Crow's Foot) sobre o `SchemaSnapshot` (ADR-MDA-025), com layout automático, pan, zoom, seleção sincronizada com a árvore e exportação em PNG, SVG e PDF. O plano recomendava desenho próprio, sem pacote novo, e pedia uma PoC com 200 tabelas e 400 chaves estrangeiras.

## Decisão

1. **Desenho próprio, sem pacote novo.** Nada foi adicionado a `Directory.Packages.props`. Descartados: bibliotecas de editor de nós (Nodify e similares, porte para o Avalonia 12 incerto e outro problema), MSAGL (layout em camadas próprio atende o critério de tempo e evita um pacote) e WebView com biblioteca JavaScript.
2. **Um modelo, três desenhistas.** `IErDiagramService` (`Application.Abstractions/Schema`, implementado em `Engines/Modeling`) transforma o snapshot em `ErDiagramModel`: caixas com posição absoluta, relacionamentos como segmentos (inclusive as marcas) e um círculo para a chave estrangeira que aceita NULL. Medidas e fonte monoespaçada estão em `ErMetrics`, então a tela (`ErPainter` no `Presentation.Controls`), o SVG e o PDF desenham a mesma figura.
3. **Layout em camadas.** A tabela vai uma camada à direita das que referencia (ciclos são cortados na primeira aresta de retorno de uma busca em profundidade; autorreferência sai pela direita); dentro da camada, quatro varreduras de baricentro; caminhos ortogonais. É determinístico e não depende da interface.
4. **Exportação.** PNG pelo mesmo `ErPainter` em um `RenderTargetBitmap` (reduzido se passar de 16.000 px); SVG 1.1 por escritor próprio (nomes escapados, cultura invariante); **PDF** por escritor próprio de uma página (PDF 1.4, fontes Courier padrão com WinAnsi, texto selecionável, página reduzida acima de 14.400 unidades). O `SKDocument` do Skia foi descartado porque exigiria referência direta ao SkiaSharp (hoje só transitiva).
5. **Acessibilidade.** A árvore da página Modelo continua sendo a alternativa com teclado e leitor de tela; o controle é focável (setas, +/−, 0) e a seleção é a mesma nos dois (`SelectedTableId`). O desenho em si não é lido por leitor de tela (limitação conhecida, igual à do editor, ADR-MDA-001).

## Critérios da PoC

| Critério | Resultado |
|---|---|
| 200 tabelas e 400 FKs com layout em menos de 2 s | teste `TwoHundredTablesAndFourHundredForeignKeys_AreLaidOutInUnderTwoSeconds` (automático) |
| PNG, SVG e PDF legíveis | PNG por smoke headless (assinatura e tamanho); SVG bem formado e PDF com `xref` conferido em testes; leitura visual no aceite manual |
| Pan e zoom fluidos | recorte por área visível e texto suprimido abaixo de 35% de zoom; medição em máquina real no aceite manual |
| Windows e Linux (X11 e Wayland) | só desenho em `DrawingContext`, sem API nativa; matriz no aceite manual |
| Licença compatível com a Apache 2.0 | nenhum componente novo |
| Diagrama e lista sincronizados | `TheTreeAndTheDiagramSelectTheSameTable` |

## Consequências

- Sem edição visual do diagrama (arrastar tabela, criar relacionamento): é só leitura nesta fase.
- Layout próprio pode ficar pior que o de uma biblioteca em grafos densos; se isso aparecer no aceite, a contingência é o MSAGL por novo ADR, com aviso antes de o pacote entrar.
