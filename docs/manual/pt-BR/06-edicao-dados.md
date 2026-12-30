# Editar dados e transações {#edicao-dados}

Você altera dados na grade de uma tabela aberta, sem escrever SQL. Nada é gravado sem você pedir.

## Quando a grade é editável {#quando-editar}

A linha é identificada pela chave primária ou, na falta dela, por um índice único sem valores nulos. São somente leitura:

- tabelas sem chave
- views
- conexões marcadas como **Somente leitura**

Um resultado de um `SELECT` digitado no editor não é editado diretamente: abra a tabela com **Abrir dados**.

## Alterar uma célula {#editar-celula}
<!-- covers: editCell -->

1. Dê duplo clique na célula, pressione {key:editCell} ou use **Editar célula**. O valor vai para o painel **Valor**.
2. Altere o valor. Enter aplica, Esc desfaz.
3. Clique em **Salvar** no rodapé (ou **Cancelar** para descartar).

**Definir NULL** grava vazio. Números e datas usam o formato ISO, por exemplo `1234.50` e `2026-12-20T08:30:00`. Datas no formato dia/mês são recusadas. Binários de até 8 KiB são editados em hexadecimal.

Mudar uma coluna de chave pede confirmação, porque outras tabelas podem ser alteradas junto (ou a gravação pode ser recusada).

## Incluir, duplicar e excluir linhas {#linhas}

No rodapé: **Adicionar linha**, **Duplicar linha** e **Excluir linha**. Numa linha nova, um campo vazio usa o padrão da coluna.

![O formulário de uma linha](shot:row-edit)

O formulário da linha tem **Salvar alterações**, que grava na hora (em produção ainda pede confirmação). Excluir abre uma janela com a pergunta; confirmado, apaga aquela linha.

## Colar várias células {#colar-celulas}

Copie um bloco de uma planilha, selecione a primeira célula e use **Colar** (ou Ctrl+V). É tudo ou nada: se uma coluna não puder ser editada, nada é colado. As linhas entram na lista de **Alterações pendentes** para você conferir.

Com alterações pendentes, a paginação, a ordenação, os filtros e o fechamento ficam bloqueados até você salvar ou descartar.

## Como a gravação funciona {#gravacao}

Ao salvar, o aplicativo grava tudo numa transação. Cada comando precisa afetar exatamente uma linha. Se outra pessoa mudou ou removeu a linha depois que você a leu, nada é gravado: atualize e refaça.

Se a conexão cair bem no momento de gravar, o aplicativo avisa que não dá para saber o resultado. Confira os dados antes de tentar de novo.

## Transação manual {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

Por padrão o **Auto-commit** está ligado: cada comando é confirmado na hora. Para juntar vários comandos:

1. Desligue o **Auto-commit** (na barra do editor, ou **Editor SQL** › **Alternar auto-commit**).
2. Se quiser, escolha o **Nível de isolamento** (o padrão é o do servidor).
3. Execute seus comandos.
4. Clique em **Confirmar (Commit)** para gravar, ou **Desfazer (Rollback)** para descartar (também em **Editor SQL** › **Confirmar transação** e **Desfazer transação**).

```sql
UPDATE produtos SET estoque = estoque - 2 WHERE id = 3;
INSERT INTO itens_pedido (pedido_id, produto_id, quantidade, preco) VALUES (20, 3, 2, 32.00);
```

A tela mostra quantas alterações estão abertas e há quanto tempo, porque a transação pode prender bloqueios no servidor. Ao fechar a sessão, escolha **Confirmar e fechar** ou **Desfazer e fechar**. Com o auto-commit desligado, use os botões, e não `COMMIT` digitado. Alguns servidores confirmam sozinhos a transação ao executar certos comandos (como os de estrutura no MySQL); o aplicativo avisa.

Enquanto há transação aberta, ações que escrevem fora do editor são recusadas.
