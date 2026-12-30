# Editor SQL {#editor-sql}

O editor SQL é a área onde escreve e executa comandos numa sessão. Tem realce de sintaxe, vários separadores e resultados por baixo do texto.

![O editor SQL com um resultado](shot:editor-results)

## Abrir um editor {#abrir-editor}
<!-- covers: newScript -->

Utilize **Editor SQL** › **Novo Editor SQL** ({key:newScript}), o botão **+** ao lado dos separadores ou o item **Editor SQL** no menu da ligação. Sem uma ligação aberta, a aplicação leva-o à lista de ligações.

## Executar comandos {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Exemplo com a base de dados de demonstração:

```sql
SELECT c.nome, c.cidade, p.data, p.total
  FROM clientes c
  JOIN encomendas p ON p.cliente_id = c.id
 ORDER BY p.total DESC;
```

- **Executar** ({key:execute}) executa a seleção ou, sem seleção, a instrução onde está o cursor.
- **Executar script** ({key:executeScript}) executa a seleção ou o texto completo.
- No menu de contexto do editor, **Executar** › **Consulta SQL num novo separador** ({key:executeNewResult}) abre o resultado num resultado separado, mantendo os anteriores.
- **Cancelar execução** ({key:cancelExecution}) interrompe o comando em curso.

As instruções de um script são executadas uma a uma, na mesma sessão. A execução para na primeira falha e não abre uma transação sozinha. Cada instrução gera um resultado (**Resultado 1**, **Resultado 2**...) ou uma contagem de linhas afetadas. Cada resultado mostra no máximo as primeiras linhas e avisa quando há mais.

Uma sessão executa uma operação de cada vez: enquanto um separador está a executar, os outros não podem executar.

Os comandos que alteram dados em produção ou que apagam algo pedem confirmação antes. Consulte [Confirmações](#confirmacoes).

## Separadores e ficheiros {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Cada separador tem o seu texto, ficheiro, resultados e estado.

- **Abrir script…** ({key:openScript}) abre um ficheiro `.sql`.
- **Guardar** ({key:save}) e **Guardar como…** ({key:saveAs}) gravam o texto.
- **Fechar separador** do editor ({key:closeEditorTab}); se houver alterações, a aplicação pergunta se deve guardar ou descartar.
- **Separador seguinte do editor** ({key:nextTab}) e **Separador anterior do editor** ({key:previousTab}).

Os ficheiros são lidos e gravados em UTF-8, preservando o BOM e as quebras de linha. Um ficheiro que não seja UTF-8 válido é lido como Latin-1, com um aviso, e guardado dessa forma.

## Menu de contexto do editor {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Clique com o botão direito no texto. O menu apresenta **Executar**, **Explicar plano**, **Ficheiro**, **Formatar** e **Assistente SQL**, além de cortar, copiar, colar e **Selecionar tudo**.

No submenu **Ficheiro**:

- **Mudar o nome do script SQL** ({key:renameScript})
- **Reverter**: descarta as alterações e volta ao texto guardado, após confirmação
- **Importar um script SQL** ({key:importScript})
- **Exportar o script SQL**

## Formatar o texto {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

No submenu **Formatar** (aplica-se à seleção):

- **Formatar SQL** ({key:formatSql}): arruma palavras e espaços
- **Para maiúsculas** ({key:upperCase}) e **Para minúsculas** ({key:lowerCase})
- **Remover espaços**, **Remover espaços iniciais** e **Remover espaços finais**
- **Transformar linha em comentário** e **Transformar comentário em código SQL**

**Selecionar tudo** ({key:editorSelectAll}) marca o texto todo.

## Localizar e substituir {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} abre o painel de pesquisa. {key:findNext} vai para a ocorrência seguinte e {key:findPrevious} para a anterior. O painel permite **Distinguir maiúsculas de minúsculas**, **Palavras inteiras**, **Utilizar expressões regulares** e substituir.

## Vários cursores e seleção em coluna {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Selecionar a ocorrência seguinte** ({key:addNextOccurrence}) da palavra selecionada.
- **Selecionar todas as ocorrências** ({key:selectAllOccurrences}).
- {key:addCursorClick} acrescenta um cursor; Esc volta a um só.
- **Seleção em coluna** ({key:columnSelection}), ou Alt enquanto arrasta o rato.

## Conclusão automática {#autocompletar}
<!-- covers: complete -->

Prima {key:complete} para ver sugestões: palavras do dialeto, tabelas e, depois de `tabela.`, colunas. Não há sugestões dentro de texto entre aspas ou de comentários.

## Modelos de código {#modelos-codigo}
<!-- covers: codeSnippets -->

Um modelo de código escreve um comando pronto a partir de uma abreviatura. Escreva a abreviatura e prima Tab, ou utilize a sugestão. Os predefinidos são: `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` e `ct`. Os campos do modelo são percorridos com Tab. O modelo apenas escreve texto, nunca executa.

![A janela de modelos de código](shot:snippets)

Abra a janela em **Editor SQL** › **Modelos de código...** (também nas Preferências). Permite **Novo**, **Duplicar**, **Guardar**, **Eliminar**, **Importar...** e **Exportar...** (ficheiro JSON). No campo **Comando**, utilize `${nome}` para um campo e `${cursor}` para a posição final. Os modelos predefinidos podem ser desativados (**Disponibilizar no editor**) ou duplicados, mas não alterados. Não guarde palavras-passe neles: o texto fica sem encriptação.

## Parâmetros e variáveis {#parametros}

Um script pode pedir valores no momento da execução:

```sql
SELECT * FROM encomendas WHERE cliente_id = :cliente AND total > :minimo;
SELECT * FROM ${tabela};
```

`:nome` é um parâmetro, enviado separadamente do SQL. `${nome}` é um trecho de texto escrito no SQL antes de executar, sem proteção contra injeção. A janela **Valores do script** pede os valores, mostra o **SQL que será executado** e não grava nada: os valores ficam apenas em memória. As ligações ODBC não aceitam `:nome`.

## Rascunhos e documentos grandes {#rascunhos}

No modo de histórico **Texto completo**, a aplicação guarda os separadores de cada ligação e restaura-os quando volta a abrir a sessão. Os textos com palavras-passe não são guardados.

Os documentos muito grandes abrem sem realce, com um aviso. Uma linha gigante deixa o editor só de leitura; o botão **Dividir em linhas** ajuda.

## Gerar UUID {#uuid}
<!-- covers: generateUuid -->

**Ferramentas** › **Gerar UUID** ({key:generateUuid}) escreve um identificador no campo, editor ou célula onde estava; se não houver local, copia-o para a área de transferência.

## Mover entre as áreas {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} leva o foco do explorador para o editor e para os resultados; {key:previousRegion} volta. É útil para trabalhar com o teclado.
