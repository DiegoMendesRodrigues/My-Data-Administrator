# Editor SQL {#editor-sql}

O editor SQL é a área em que você escreve e executa comandos numa sessão. Ele tem realce de sintaxe, várias abas e resultados embaixo do texto.

![O editor SQL com um resultado](shot:editor-results)

## Abrir um editor {#abrir-editor}
<!-- covers: newScript -->

Use **Editor SQL** › **Novo Editor SQL** ({key:newScript}), o botão **+** ao lado das abas ou o item **Editor SQL** no menu da conexão. Sem conexão aberta, o aplicativo leva à lista de conexões.

## Executar comandos {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Exemplo com o banco de demonstração:

```sql
SELECT c.nome, c.cidade, p.data, p.total
  FROM clientes c
  JOIN pedidos p ON p.cliente_id = c.id
 ORDER BY p.total DESC;
```

- **Executar** ({key:execute}) roda a seleção ou, sem seleção, a instrução onde está o cursor.
- **Executar script** ({key:executeScript}) roda a seleção ou o texto inteiro.
- No menu de contexto do editor, **Executar** › **Consulta SQL em uma nova aba** ({key:executeNewResult}) abre o resultado num resultado separado, mantendo os anteriores.
- **Cancelar execução** ({key:cancelExecution}) interrompe o comando em andamento.

As instruções de um script rodam uma a uma, na mesma sessão. A execução para na primeira falha e não abre transação sozinha. Cada instrução gera um resultado (**Resultado 1**, **Resultado 2**...) ou uma contagem de linhas afetadas. Cada resultado mostra no máximo as primeiras linhas e avisa quando há mais.

Uma sessão roda uma operação por vez: enquanto uma aba executa, as outras não podem executar.

Comandos que alteram dados em produção ou que apagam algo pedem confirmação antes. Veja [Confirmações](#confirmacoes).

## Abas e arquivos {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Cada aba tem seu texto, arquivo, resultados e estado.

- **Abrir script…** ({key:openScript}) abre um arquivo `.sql`.
- **Salvar** ({key:save}) e **Salvar como…** ({key:saveAs}) gravam o texto.
- **Fechar aba** do editor ({key:closeEditorTab}); se houver alterações, o aplicativo pergunta se deve salvar ou descartar.
- **Próxima aba do editor** ({key:nextTab}) e **Aba anterior do editor** ({key:previousTab}).

Arquivos são lidos e gravados em UTF-8, preservando BOM e quebra de linha. Um arquivo que não é UTF-8 válido é lido como Latin-1, com aviso, e salvo assim.

## Menu de contexto do editor {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Clique com o botão direito no texto. O menu traz **Executar**, **Explicar plano**, **Arquivo**, **Formatar** e **Assistente SQL**, além de recortar, copiar, colar e **Selecionar Tudo**.

No submenu **Arquivo**:

- **Renomear o script SQL** ({key:renameScript})
- **Reverter**: descarta as alterações e volta ao texto salvo, após confirmação
- **Importar um script SQL** ({key:importScript})
- **Exportar o script SQL**

## Formatar o texto {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

No submenu **Formatar** (vale para a seleção):

- **Formatar SQL** ({key:formatSql}): arruma palavras e espaços
- **Para Maiúscula** ({key:upperCase}) e **Para Minúscula** ({key:lowerCase})
- **Remover espaços**, **Remover espaços iniciais** e **Remover espaços finais**
- **Transformar linha em comentário** e **Transformar comentário em código SQL**

**Selecionar Tudo** ({key:editorSelectAll}) marca o texto todo.

## Localizar e substituir {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} abre o painel de busca. {key:findNext} vai à próxima ocorrência e {key:findPrevious} à anterior. O painel permite **Diferenciar maiúsculas e minúsculas**, **Palavras inteiras**, **Usar expressões regulares** e substituir.

## Vários cursores e seleção em coluna {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Selecionar a próxima ocorrência** ({key:addNextOccurrence}) da palavra selecionada.
- **Selecionar todas as ocorrências** ({key:selectAllOccurrences}).
- {key:addCursorClick} acrescenta um cursor; Esc volta a um só.
- **Seleção em coluna** ({key:columnSelection}), ou Alt com o mouse arrastando.

## Autocompletar {#autocompletar}
<!-- covers: complete -->

Pressione {key:complete} para ver sugestões: palavras do dialeto, tabelas e, depois de `tabela.`, colunas. Não há sugestões dentro de textos entre aspas ou comentários.

## Modelos de código {#modelos-codigo}
<!-- covers: codeSnippets -->

Um modelo de código escreve um comando pronto a partir de uma abreviação. Digite a abreviação e pressione Tab, ou use a sugestão. Os prontos são: `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` e `ct`. Os campos do modelo são percorridos com Tab. O modelo só escreve texto, nunca executa.

![A janela de modelos de código](shot:snippets)

Abra a janela em **Editor SQL** › **Modelos de código...** (também em Preferências). Ela permite **Novo**, **Duplicar**, **Salvar**, **Excluir**, **Importar...** e **Exportar...** (arquivo JSON). No campo **Comando**, use `${nome}` para um campo e `${cursor}` para a posição final. Os modelos prontos podem ser desligados (**Oferecer no editor**) ou duplicados, mas não alterados. Não guarde senhas neles: o texto fica sem criptografia.

## Parâmetros e variáveis {#parametros}

Um script pode pedir valores na hora de executar:

```sql
SELECT * FROM pedidos WHERE cliente_id = :cliente AND total > :minimo;
SELECT * FROM ${tabela};
```

`:nome` é um parâmetro, enviado separado do SQL. `${nome}` é um trecho de texto escrito no SQL antes de executar, sem proteção contra injeção. A janela **Valores do script** pede os valores, mostra o **SQL que será executado** e não grava nada: os valores ficam só na memória. Conexões ODBC não aceitam `:nome`.

## Rascunhos e documentos grandes {#rascunhos}

No modo de histórico **Texto completo**, o aplicativo guarda as abas de cada conexão e as restaura quando você abre a sessão de novo. Textos com senhas não são guardados.

Documentos muito grandes abrem sem realce, com aviso. Uma linha gigante deixa o editor somente leitura; o botão **Quebrar em linhas** ajuda.

## Gerar UUID {#uuid}
<!-- covers: generateUuid -->

**Ferramentas** › **Gerar UUID** ({key:generateUuid}) escreve um identificador no campo, editor ou célula em que você estava; sem lugar, copia para a área de transferência.

## Mover entre as áreas {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} leva o foco do explorador ao editor e aos resultados; {key:previousRegion} volta. É útil para trabalhar pelo teclado.
