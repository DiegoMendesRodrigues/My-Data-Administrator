# Editar dados e transações {#edicao-dados}

Altera dados na grelha de uma tabela aberta, sem escrever SQL. Nada é gravado sem o pedir.

## Quando a grelha é editável {#quando-editar}

A linha é identificada pela chave primária ou, na sua falta, por um índice único sem valores nulos. São só de leitura:

- tabelas sem chave
- views
- ligações marcadas como **Só de leitura**

O resultado de um `SELECT` escrito no editor não é editado diretamente: abra a tabela com **Abrir dados**.

## Alterar uma célula {#editar-celula}
<!-- covers: editCell -->

1. Faça duplo clique na célula, prima {key:editCell} ou utilize **Editar célula**. O valor vai para o painel **Valor**.
2. Altere o valor. Enter aplica, Esc anula.
3. Clique em **Guardar** no rodapé (ou em **Cancelar** para descartar).

**Definir NULL** grava vazio. Os números e as datas utilizam o formato ISO, por exemplo `1234.50` e `2026-12-20T08:30:00`. As datas no formato dia/mês são recusadas. Os binários até 8 KiB são editados em hexadecimal.

Alterar uma coluna de chave pede confirmação, porque outras tabelas podem ser alteradas em conjunto (ou a gravação pode ser recusada).

## Incluir, duplicar e eliminar linhas {#linhas}

No rodapé: **Adicionar linha**, **Duplicar linha** e **Eliminar linha**. Numa linha nova, um campo vazio utiliza a predefinição da coluna.

![O formulário de uma linha](shot:row-edit)

O formulário da linha tem **Guardar alterações**, que grava de imediato (em produção ainda pede confirmação). Eliminar abre uma janela com a pergunta; se confirmar, apaga essa linha.

## Colar várias células {#colar-celulas}

Copie um bloco de uma folha de cálculo, selecione a primeira célula e utilize **Colar** (ou Ctrl+V). É tudo ou nada: se uma coluna não puder ser editada, nada é colado. As linhas entram na lista de **Alterações pendentes** para as verificar.

Com alterações pendentes, a paginação, a ordenação, os filtros e o fecho ficam bloqueados até guardar ou descartar.

## Como funciona a gravação {#gravacao}

Ao guardar, a aplicação grava tudo numa transação. Cada comando tem de afetar exatamente uma linha. Se outra pessoa alterou ou removeu a linha depois de a ter lido, nada é gravado: atualize e repita.

Se a ligação cair mesmo no momento da gravação, a aplicação avisa que não é possível saber o resultado. Verifique os dados antes de tentar novamente.

## Transação manual {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

Por predefinição, o **Auto-commit** está ativado: cada comando é confirmado de imediato. Para juntar vários comandos:

1. Desative o **Auto-commit** (na barra do editor, ou em **Editor SQL** › **Alternar auto-commit**).
2. Se quiser, escolha o **Nível de isolamento** (a predefinição é a do servidor).
3. Execute os seus comandos.
4. Clique em **Confirmar (Commit)** para gravar, ou em **Anular (Rollback)** para descartar (também em **Editor SQL** › **Confirmar transação** e **Anular transação**).

```sql
UPDATE produtos SET stock = stock - 2 WHERE id = 3;
INSERT INTO linhas_encomenda (encomenda_id, produto_id, quantidade, preco) VALUES (20, 3, 2, 32.00);
```

O ecrã mostra quantas alterações estão abertas e há quanto tempo, porque a transação pode manter bloqueios no servidor. Ao fechar a sessão, escolha **Confirmar e fechar** ou **Anular e fechar**. Com o auto-commit desativado, utilize os botões e não um `COMMIT` escrito. Alguns servidores confirmam sozinhos a transação ao executar certos comandos (como os de estrutura no MySQL); a aplicação avisa.

Enquanto houver uma transação aberta, as ações que escrevem fora do editor são recusadas.
