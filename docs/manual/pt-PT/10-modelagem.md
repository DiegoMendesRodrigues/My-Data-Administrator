# Modelação e diagrama ER {#modelagem}

A página **Modelo** mostra a estrutura de uma base de dados: tabelas, colunas, chaves, chaves estrangeiras, índices e restrições. Nada é alterado na base de dados. Aplica-se às bases de dados relacionais.

## Ler a estrutura {#ler-estrutura}
<!-- covers: pageModel -->

1. Abra uma ligação.
2. Vá a **Ferramentas** › **Modelo** (ou **Ver modelo** no menu de uma tabela ou da pasta **Tabelas**).
3. Escolha a **Ligação aberta** e, se quiser, o **Esquema (opcional)**.
4. Clique em **Ler estrutura**.

![A árvore da estrutura](shot:model-tree)

Os **Avisos da leitura** indicam o que não entrou no modelo. **Guardar modelo...** grava um ficheiro `.mdamodel.json` sem endereço nem palavra-passe; **Abrir modelo...** volta a abri-lo mais tarde, mesmo sem ligação.

## Diagrama ER {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

A vista **Diagrama** desenha as tabelas e as relações.

![O diagrama de relações](shot:model-diagram)

- Arraste para mover, ou utilize as setas ({key:pan}).
- A roda do rato, {key:zoomIn} e {key:zoomOut} controlam o zoom; {key:zoomReset} ajusta ao ecrã.
- Clique numa tabela para a selecionar; a árvore acompanha e é a alternativa para teclado e leitor de ecrã.
- **Ecrã inteiro** amplia o diagrama; Esc sai.
- **Exportar PNG**, **Exportar SVG** e **Exportar PDF** guardam o desenho.

## Gerar DDL {#gerar-ddl}

Escolha a base de dados em **Gerar DDL para** e clique em **Gerar DDL**. A pré-visualização não é executada. Ao converter para outra base de dados, a aplicação indica o que não tem equivalente como **Incompatível** ou **Aviso**.

## Dicionário de dados {#dicionario}

Na página Modelo, **Dicionário (Markdown)** ou **Dicionário (HTML)** gera um documento com as tabelas, colunas, chaves, índices e restrições, sem utilizar IA.
