# Resultados e grelha {#resultados}

Os resultados aparecem por baixo do editor e também quando utiliza **Abrir dados** numa tabela. A linha do resultado mostra o comando que o gerou.

## Três vistas {#visoes}

Os separadores à esquerda alternam entre:

- **Grelha**: linhas e colunas
- **Texto**: o resultado como texto
- **Registo**: uma linha de cada vez, campo a campo (só de leitura)

A grelha mostra o número da linha e um ícone do tipo de cada coluna.

## Navegar e copiar {#navegar-grade}
<!-- covers: refreshResult -->

No rodapé há **Atualizar** ({key:refreshResult}), **Primeira linha**, **Linha anterior**, **Linha seguinte**, **Última linha**, **Exportar dados** e o **Tamanho do conjunto de resultados** (por predefinição 200). Numa tabela aberta, **Linha seguinte** no fim da página lê a página seguinte.

Para copiar, selecione a célula ou várias linhas e utilize Ctrl+C.

O menu do botão direito de uma célula oferece **Copiar**, **Colar**, **Filtrar**, **Limpar filtros**, **Ordenar** (**Por ordem ascendente** ou **Por ordem descendente**), **Editar**, **Guardar valor como...**, **Exportar dados...**, **Agrupar e calcular...**, **Mapa**, **Gráfico...** e **Atualizar**.

## Abrir os dados de uma tabela {#abrir-dados}

![Os dados de uma tabela](shot:table-data)

**Abrir dados** (ou um duplo clique na tabela) mostra uma página de linhas. Ordene clicando no cabeçalho: a ordenação é feita na base de dados, sobre a tabela inteira. Sem chave primária nem ordenação, a ordem pode mudar entre páginas.

Se a leitura falhar, a área mostra o motivo e o botão **Tentar novamente**.

## Filtrar e ordenar {#filtros}

Utilize **Personalizar filtros** para abrir a janela **Ordenação e filtro do resultado**.

![A janela de filtros](shot:table-filter)

Em cada coluna define **Visível**, **Fixada** (não se desloca para os lados), **Ordem** (**Ascendente** ou **Descendente**), **Critério** e **Valor**. Há um campo **Procurar coluna pelo nome**. Os critérios são: **é igual a**, **é diferente de**, **contém**, **começa por**, **menor que**, **menor ou igual a**, **maior que**, **maior ou igual a**, **é nulo** e **não é nulo**. Clique em **Aplicar**.

Numa tabela aberta, o filtro é aplicado na base de dados, sobre a tabela inteira. Num resultado do editor, aplica-se apenas às linhas já carregadas e não executa o comando novamente. A janela indica qual é o caso.

**Remover todos os filtros** volta ao original.

## Painel Valor {#painel-valor}
<!-- covers: saveValue -->

À direita fica o painel **Valor**, com o conteúdo da célula selecionada. Reconhece e mostra **Texto**, **JSON**, **XML**, **Hexadecimal**, **Imagem** (com **Ampliar**, **Reduzir** e **Ajustar**) e **Documento**. Documentos como PDF e Office não são apresentados: guarde-os e abra-os noutro programa.

O botão **Guardar valor como...** grava o conteúdo num ficheiro. As imagens muito grandes (acima de 20 MB ou 50 megapíxeis) só podem ser guardadas. Para valores lidos em parte, utilize **Carregar o valor completo** (até 16 MiB). Nas colunas binárias editáveis há **Substituir pelo conteúdo de um ficheiro…**.

## Agrupar e calcular {#agrupar}
<!-- covers: gridGroup -->

**Agrupar e calcular...** (no rodapé ou no menu da célula) soma e resume dados sem escrever SQL.

1. Em **Calcular sobre**, escolha as linhas carregadas, as selecionadas, a **Tabela inteira** ou a **Consulta inteira (executa novamente)**.
2. Em **Agrupar por**, marque as colunas.
3. Escolha os **Cálculos**: **Contagem**, **Distintos**, **Nulos**, **Soma**, **Média**, **Mínimo** e **Máximo**.
4. Clique em **Calcular**. O resultado abre num novo separador.

Para saber o total por cidade, abra `vw_encomendas_por_cliente`, agrupe por `cidade` e some `total`. O ecrã avisa quando o resultado é truncado ou aproximado.

## Gráficos {#graficos}
<!-- covers: gridChart -->

A vista **Gráfico** (ou **Gráfico...** no menu) desenha as linhas carregadas. Escolha o **Tipo de gráfico** (**Barras**, **Linhas**, **Dispersão** ou **Circular**), as **Categorias (eixo X)** e os **Valores (séries)**. Há a **Tabela do gráfico**, para ler os números, e **Guardar PNG...**.

![Um gráfico de barras](shot:chart)

O gráfico circular utiliza uma única série e não aceita valores negativos; a dispersão exige números no eixo X.

## Mapa {#mapa}
<!-- covers: gridMap -->

Quando o resultado tem uma coluna espacial, ou colunas de latitude e longitude, a vista **Mapa** desenha os pontos e as formas. O mapa funciona sem Internet, com contornos do Natural Earth, e permite **Guardar PNG**. Em **Camada** escolhe **Longitude e latitude** ou **Plano**. Há um limite de formas e de complexidade, indicado no próprio ecrã.

As colunas espaciais são só de leitura. DuckDB, Oracle, Db2 e Firebird não desenham geometrias.
