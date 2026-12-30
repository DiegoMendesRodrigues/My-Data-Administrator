# Modelagem e diagrama ER {#modelagem}

A página **Modelo** mostra a estrutura de um banco: tabelas, colunas, chaves, chaves estrangeiras, índices e restrições. Nada é alterado no banco. Vale para os bancos relacionais.

## Ler a estrutura {#ler-estrutura}
<!-- covers: pageModel -->

1. Abra uma conexão.
2. Vá em **Ferramentas** › **Modelo** (ou **Visualizar Modelo** no menu de uma tabela ou da pasta **Tabelas**).
3. Escolha a **Conexão aberta** e, se quiser, o **Schema (opcional)**.
4. Clique em **Ler estrutura**.

![A árvore da estrutura](shot:model-tree)

Os **Avisos da leitura** indicam o que não entrou no modelo. **Salvar modelo...** grava um arquivo `.mdamodel.json` sem endereço nem senha; **Abrir modelo...** o reabre depois, mesmo sem conexão.

## Diagrama ER {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

A visão **Diagrama** desenha as tabelas e os relacionamentos.

![O diagrama de relacionamentos](shot:model-diagram)

- Arraste para mover, ou use as setas ({key:pan}).
- A roda do mouse, {key:zoomIn} e {key:zoomOut} controlam o zoom; {key:zoomReset} ajusta à tela.
- Clique numa tabela para selecioná-la; a árvore acompanha e é a alternativa para teclado e leitor de tela.
- **Tela cheia** amplia o diagrama; Esc sai.
- **Exportar PNG**, **Exportar SVG** e **Exportar PDF** salvam o desenho.

## Gerar DDL {#gerar-ddl}

Escolha o banco em **Gerar DDL para** e clique em **Gerar DDL**. A prévia não é executada. Ao converter para outro banco, o aplicativo indica o que não tem equivalente como **Incompatível** ou **Aviso**.

## Dicionário de dados {#dicionario}

Na página Modelo, **Dicionário (Markdown)** ou **Dicionário (HTML)** gera um documento com as tabelas, colunas, chaves, índices e restrições, sem usar IA.
