# Resultados e grade {#resultados}

Os resultados aparecem abaixo do editor e também quando você usa **Abrir dados** numa tabela. A linha do resultado mostra o comando que a gerou.

## Três visões {#visoes}

As abas à esquerda alternam entre:

- **Grade**: linhas e colunas
- **Texto**: o resultado como texto
- **Registro**: uma linha por vez, campo a campo (somente leitura)

A grade mostra o número da linha e um ícone do tipo de cada coluna.

## Navegar e copiar {#navegar-grade}
<!-- covers: refreshResult -->

No rodapé há **Atualizar** ({key:refreshResult}), **Primeira linha**, **Linha anterior**, **Próxima linha**, **Última linha**, **Exportar dados** e o **Tamanho do conjunto de resultados** (por padrão 200). Numa tabela aberta, **Próxima linha** no fim da página lê a página seguinte.

Para copiar, selecione a célula ou várias linhas e use Ctrl+C.

O menu de clique direito de uma célula oferece **Copiar**, **Colar**, **Filtrar**, **Limpar Filtros**, **Ordenar** (**De forma crescente** ou **De forma decrescente**), **Editar**, **Salvar valor como...**, **Exportar dados...**, **Agrupar e calcular...**, **Mapa**, **Gráfico...** e **Atualizar**.

## Abrir os dados de uma tabela {#abrir-dados}

![Os dados de uma tabela](shot:table-data)

**Abrir dados** (ou duplo clique na tabela) mostra uma página de linhas. Ordene clicando no cabeçalho: a ordenação é feita no banco, na tabela inteira. Sem chave primária nem ordenação, a ordem pode mudar entre páginas.

Se a leitura falhar, a área mostra o motivo e o botão **Tentar de novo**.

## Filtrar e ordenar {#filtros}

Use **Personalizar filtros** para abrir a janela **Ordenação e filtro do resultado**.

![A janela de filtros](shot:table-filter)

Em cada coluna você define **Visível**, **Fixada** (não rola para os lados), **Ordem** (**Crescente** ou **Decrescente**), **Critério** e **Valor**. Há um campo **Buscar coluna por nome**. Os critérios são: **é igual a**, **é diferente de**, **contém**, **começa com**, **menor que**, **menor ou igual a**, **maior que**, **maior ou igual a**, **é nulo** e **não é nulo**. Clique em **Aplicar**.

Numa tabela aberta, o filtro vale no banco, para a tabela inteira. Num resultado do editor, ele vale só para as linhas já carregadas e não executa o comando de novo. A janela informa qual é o caso.

**Remover todos os filtros** volta ao original.

## Painel Valor {#painel-valor}
<!-- covers: saveValue -->

À direita fica o painel **Valor**, com o conteúdo da célula selecionada. Ele reconhece e mostra **Texto**, **JSON**, **XML**, **Hexadecimal**, **Imagem** (com **Aproximar**, **Afastar** e **Ajustar**) e **Documento**. Documentos como PDF e Office não são exibidos: salve e abra em outro programa.

O botão **Salvar valor como...** grava o conteúdo num arquivo. Imagens muito grandes (acima de 20 MB ou 50 megapixels) só podem ser salvas. Para valores lidos em parte, use **Carregar o valor completo** (até 16 MiB). Em colunas binárias editáveis há **Substituir pelo conteúdo de um arquivo…**.

## Agrupar e calcular {#agrupar}
<!-- covers: gridGroup -->

**Agrupar e calcular...** (no rodapé ou no menu da célula) soma e resume dados sem escrever SQL.

1. Em **Calcular sobre**, escolha as linhas carregadas, as selecionadas, a **Tabela inteira** ou a **Consulta inteira (executa de novo)**.
2. Em **Agrupar por**, marque as colunas.
3. Escolha os **Cálculos**: **Contagem**, **Distintos**, **Nulos**, **Soma**, **Média**, **Mínimo** e **Máximo**.
4. Clique em **Calcular**. O resultado abre numa nova aba.

Para saber o total por cidade, abra `vw_pedidos_por_cliente`, agrupe por `cidade` e some `total`. A tela avisa quando o resultado é cortado ou aproximado.

## Gráficos {#graficos}
<!-- covers: gridChart -->

A visão **Gráfico** (ou **Gráfico...** no menu) desenha as linhas carregadas. Escolha o **Tipo de gráfico** (**Barras**, **Linhas**, **Dispersão** ou **Pizza**), as **Categorias (eixo X)** e os **Valores (séries)**. Há a **Tabela do gráfico**, para ler os números, e **Salvar PNG...**.

![Um gráfico de barras](shot:chart)

A pizza usa uma só série e não aceita valores negativos; a dispersão exige números no eixo X.

## Mapa {#mapa}
<!-- covers: gridMap -->

Quando o resultado tem coluna espacial, ou colunas de latitude e longitude, a visão **Mapa** desenha os pontos e formas. O mapa funciona sem internet, com contornos do Natural Earth, e permite **Salvar PNG**. Em **Camada** você escolhe **Longitude e latitude** ou **Plano**. Há um limite de formas e de complexidade, informado na própria tela.

Colunas espaciais são somente leitura. DuckDB, Oracle, Db2 e Firebird não desenham geometrias.
