# Importar e exportar {#importar-exportar}

Você leva dados de uma tabela ou consulta para um arquivo, e traz um arquivo para uma tabela. Funciona nos bancos relacionais (o ODBC só exporta).

## Exportar {#exportar}

Há três caminhos: **Exportar dados** no rodapé da grade, **Exportar dados...** no menu da célula ou no menu da tabela.

![A exportação de dados](shot:export-panel)

1. Ajuste as **Opções de exportação**, se quiser.
2. Clique em **Exportar dados** e escolha o nome e o formato do arquivo.
3. Acompanhe o progresso; **Cancelar** interrompe.

Os formatos são **CSV**, **TSV**, **JSON**, **JSON Lines** (um objeto por linha), **Excel (XLSX)** e **Script SQL (INSERT)**.

As opções são **Cabeçalho** (nomes das colunas), **BOM UTF-8 (Excel)** e **Proteger fórmulas** (evita que textos virem fórmulas numa planilha).

A exportação lê a tabela inteira (com o filtro e a ordem da grade), não só a página. Exportar o resultado de uma consulta executa o comando de novo. O XLSX tem limite de 1.048.575 linhas, e o aplicativo avisa quando corta ou converte algum valor.

## Importar {#importar}

Use **Importar dados...** no menu de uma tabela, da pasta **Tabelas** ou da conexão. Abre o assistente **Transferência de dados**.

![O assistente de importação](shot:import-panel)

1. **Origem da importação**: escolha o **Formato de origem**: CSV, TSV, XLSX, JSON ou JSONL.
2. **Arquivo de entrada**: escolha o arquivo. Ajuste **A primeira linha é o cabeçalho**, **Codificação Latin-1 (em vez de UTF-8)** e o delimitador.
3. **Mapeamento de tabelas**: escolha **Tabela existente** ou **Nova tabela** e ligue cada coluna da tabela a uma coluna do arquivo. Para uma tabela nova, confira os tipos sugeridos e a chave primária.
4. **Configurações de carga de dados**: em XLSX, escolha a **Planilha**; marque, se quiser, **Campo vazio em coluna de texto vira NULL**.
5. **Confirmação**: confira o resumo e clique em **Importar**.

Use **Avançar** e **Voltar** para andar entre os passos.

As linhas válidas são inseridas e continuam no banco mesmo que outras falhem. Importar o mesmo arquivo de novo pode duplicar linhas. No fim, o aplicativo mostra quantas entraram e quais não entraram, e você pode salvar o relatório em TXT, CSV ou XLSX.

Para praticar, exporte a tabela `produtos` em CSV e importe-a numa tabela nova chamada `produtos_copia`.
