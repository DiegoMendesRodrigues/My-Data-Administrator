# ADR-MDA-078 — Imagens e documentos no painel Valor

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. **Implementado** na Sprint 82 (26/12/2026). |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-030, RNF-MDA-007 |
| Substitui | — (estende a decisão 2 do [ADR-MDA-057](ADR-MDA-057-edicao-no-resultado-e-filtros-da-grade.md)) |

## Contexto

O painel "Valor" mostra binário como hexadecimal, até 8 KiB, e texto sem formatação. Quem guarda imagens, JSON, XML ou PDF no banco precisa ver ou salvar o conteúdo. Esse conteúdo não é confiável: pode estar corrompido ou ter sido feito para travar o decodificador.

O responsável decidiu em 25/12/2026 que PDF serve apenas para salvar.

## Opções consideradas

1. **Detectar pela assinatura e decodificar com o que o Avalonia já traz** — sem pacote novo; cobre PNG, JPEG, GIF, BMP e WebP.
2. **Componente nativo para PDF** — mostra o documento, mas acrescenta binários por plataforma e superfície de ataque. Descartado na v1 pela decisão acima.
3. **Abrir no programa padrão do sistema** — nenhum código de exibição, mas executa conteúdo não confiável fora do aplicativo.

## Decisão

Opção 1.

- **`ContentDetector`** identifica o tipo pelos primeiros bytes, nunca pelo nome da coluna nem por extensão. Fica em `Presentation.ViewModels`, sem Avalonia.
- **Modos do painel:** texto, JSON formatado, XML formatado, hexadecimal e imagem (ajustar, zoom, dimensões). A escolha é automática e pode ser trocada.
- **PDF e arquivos do Office:** só tipo, tamanho e "Salvar como".
- **"Salvar como"** vale para qualquer valor e grava os bytes originais, sem conversão, por arquivo temporário e renomeação. A extensão sugerida vem do tipo detectado.
- **Formatar não altera:** a edição continua sobre o valor original (ADR-057). JSON ou XML inválido aparece como texto. JSON não perde dígitos nem a ordem das chaves.
- **Limites:** exibição até 20 MiB e 50 megapixels; acima disso, só salvar. GIF mostra o primeiro quadro.
- **Leitura.** A página lê hoje as células inteiras. A primeira tarefa da sprint é medir esse custo; se for alto, a célula binária passa a ser lida sob demanda pela chave da linha, o que exige emendar este ADR, pois muda a leitura da grade.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Nenhum item no menu principal. Os modos ficam numa barra no painel "Valor", com ícones: `Text` existente; `Image`, `Code` e `Document` novos. "Salvar valor como..." entra no painel e no menu da célula, com `SaveAs`, e a entrada `saveValue` no `ShortcutRegistry`.
- **Tela.** O próprio painel "Valor" do `ResultGridView`, sem janela nova.
- **Progresso.** Decodificar, formatar e, se houver, ler a célula sob demanda: indeterminada, após meio segundo. Salvar: bytes gravados de N acima de 1 MiB. Trocar de célula cancela.
- **Resultado.** Conteúdo inválido, grande demais ou não suportado aparece no lugar da prévia, com ícone e a opção de salvar. Salvar confirma com o caminho, ou mostra a falha.
- **Reaproveitar.** `IScriptFileService` para escolher o arquivo, `AtomicFile` (C4) e o realce do `SqlEditorHost` se a gramática já vier no pacote. Pan e zoom saem do `ErDiagramControl` para o componente comum C6, criado aqui e usado também no mapa.

## Segurança

- As dimensões são lidas do cabeçalho e conferidas **antes** de decodificar, fora da thread da interface e com cancelamento ao trocar de célula. Falha do decodificador vira mensagem.
- XML com `DtdProcessing.Prohibit` e sem resolvedor externo. HTML e SVG aparecem só como texto.
- Nada é aberto no programa padrão, e nenhum link é seguido.
- Nada é gravado em pasta temporária do sistema: o arquivo temporário do "Salvar como" fica na pasta de destino.
- O conteúdo não vai para log, auditoria nem IA.

## Consequências

- O decodificador é o Skia nativo, no processo. Os limites reduzem o risco, mas uma falha nativa ainda derrubaria o aplicativo; as versões do Avalonia e do Skia precisam ficar em dia.
- O modo JSON serve de base para o editor de documentos do ADR-MDA-080.
- Nenhum pacote novo e nenhuma mudança nos conectores, salvo se a medição pedir.

## Fora do escopo

Exibir PDF ou Office (outro ADR), áudio, vídeo, SVG desenhado, trocar a imagem no banco e miniaturas na grade.

## Validação

- **PoC:** ler as dimensões sem decodificar com as APIs disponíveis em `Presentation.Controls`, que hoje não referencia o Skia diretamente; memória de uma página com 200 BLOBs de 1 MiB.
- **Pronto quando** arquivos cortados, bombas de imagem, XML com entidades e JSON muito aninhado não derrubam nem travam o aplicativo, e o arquivo salvo é idêntico, byte a byte, ao valor do banco.

## Resultado da implementação (26/12/2026)

- O tamanho da imagem é lido do cabeçalho (PNG, JPEG, GIF, BMP e WebP) por leitor próprio, antes de decodificar, sem pacote.
- **Custo da página medido** (SQLite, 200 linhas com BLOB de 1 MiB, Windows): 200 MiB retidos e 187 ms de leitura, igual ao que a grade já fazia. A leitura sob demanda **não foi implementada**: muda a leitura da grade e pede emenda a este ADR, a decidir pelo responsável.
