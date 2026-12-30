# Importar e exportar {#importar-exportar}

Leva dados de uma tabela ou consulta para um ficheiro, e traz um ficheiro para uma tabela. Funciona nas bases de dados relacionais (o ODBC apenas exporta).

## Exportar {#exportar}

Há três caminhos: **Exportar dados** no rodapé da grelha, **Exportar dados...** no menu da célula ou no menu da tabela.

![A exportação de dados](shot:export-panel)

1. Ajuste as **Opções de exportação**, se quiser.
2. Clique em **Exportar dados** e escolha o nome e o formato do ficheiro.
3. Acompanhe o progresso; **Cancelar** interrompe.

Os formatos são **CSV**, **TSV**, **JSON**, **JSON Lines** (um objeto por linha), **Excel (XLSX)** e **Script SQL (INSERT)**.

As opções são **Cabeçalho** (nomes das colunas), **BOM UTF-8 (Excel)** e **Proteger fórmulas** (evita que textos se transformem em fórmulas numa folha de cálculo).

A exportação lê a tabela inteira (com o filtro e a ordem da grelha), e não apenas a página. Exportar o resultado de uma consulta executa o comando novamente. O XLSX tem um limite de 1.048.575 linhas, e a aplicação avisa quando trunca ou converte algum valor.

## Importar {#importar}

Utilize **Importar dados...** no menu de uma tabela, da pasta **Tabelas** ou da ligação. Abre o assistente **Transferência de dados**.

![O assistente de importação](shot:import-panel)

1. **Origem da importação**: escolha o **Formato de origem**: CSV, TSV, XLSX, JSON ou JSONL.
2. **Ficheiro de entrada**: escolha o ficheiro. Ajuste **A primeira linha é o cabeçalho**, **Codificação Latin-1 (em vez de UTF-8)** e o delimitador.
3. **Mapeamento de tabelas**: escolha **Tabela existente** ou **Nova tabela** e associe cada coluna da tabela a uma coluna do ficheiro. Para uma tabela nova, verifique os tipos sugeridos e a chave primária.
4. **Definições de carregamento de dados**: em XLSX, escolha a **Folha**; marque, se quiser, **Um campo vazio numa coluna de texto passa a NULL**.
5. **Confirmação**: verifique o resumo e clique em **Importar**.

Utilize **Seguinte** e **Anterior** para percorrer os passos.

As linhas válidas são inseridas e permanecem na base de dados mesmo que outras falhem. Importar novamente o mesmo ficheiro pode duplicar linhas. No fim, a aplicação mostra quantas entraram e quais não entraram, e pode guardar o relatório em TXT, CSV ou XLSX.

Para praticar, exporte a tabela `produtos` em CSV e importe-a para uma tabela nova chamada `produtos_copia`.
