# Administração e objetos do banco {#administracao}

Criar, alterar e excluir tabelas, índices e outros objetos, sem escrever SQL. Toda ação mostra o comando antes de rodar e exige confirmação.

## Criar uma tabela {#tela-tabela}
<!-- covers: newTable -->

No clique direito da pasta **Tabelas**, escolha **Criar nova tabela...** ({key:newTable}).

![A tela de nova tabela](shot:admin-create-table)

No alto ficam o **Nome da tabela**, a **Descrição da tabela** (nem todo banco guarda) e, quando houver, o tipo. As abas são:

- **Colunas**: **Nome da coluna**, **Tipo de dados**, **Comprimento**, **Não nulo**, **Incremento automático**, **Chave primária**, **Padrão** e **Descrição**
- **Chaves**: chaves únicas compostas e restrições `CHECK`
- **Chaves estrangeiras**: colunas, **Tabela de destino**, colunas de destino, **Ao excluir** e **Ao atualizar**
- **Índices**: nome, colunas e **Única**
- **Referências**: chaves de outras tabelas que apontam para esta
- **Triggers**: abre um modelo no editor
- **DDL**: o comando, atualizado enquanto você preenche
- **Virtual**: itens que existem só no aplicativo e não são guardados ao fechar a aba

Clique em **Salvar**, confira o comando e use **Confirmar e criar**. **Reverter** descarta o que você mudou. Se a criação parar no meio, o aplicativo diz quantos passos foram aplicados.

## Alterar uma tabela {#alterar-tabela}

No menu da tabela, **Editar...** abre a mesma tela na aba escolhida. Ao salvar, confira os comandos e use **Confirmar e executar**. Em alguns casos a tela recusa mudanças que perderiam informação (por exemplo, índice parcial) e pede o editor SQL.

Bancos sem suporte à tela mostram o aviso. O Firebird não permite renomear tabelas, e no SQLite algumas alterações de coluna não são possíveis.

## Copiar e colar tabela {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Selecione a tabela e use {key:copyTable}; selecione o destino e use {key:pasteTable} (ou **Copiar** e **Colar** no menu). A janela **Colar tabela** pede o **Nome da nova tabela**, permite **Copiar também os dados** e mostra o comando em **Conferir comando**. Chaves estrangeiras não são copiadas.

## Renomear, esvaziar e excluir {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Renomear** ({key:renameTable}): não atualiza views e procedimentos que usam a tabela.
- **Esvaziar tabela**: apaga as linhas e mantém a tabela. No SQLite e no Firebird é um `DELETE`, que dispara gatilhos.
- **Excluir tabela** ({key:dropTable}): apaga a tabela e os dados.

Os três mostram a janela com o **Script que será executado** e pedem **Executar**. Em perfil somente leitura, a ação é bloqueada. No MySQL e em outros, o banco confirma a instrução na hora: não há como desfazer.

## Esquemas, views e outros objetos {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Conforme o banco, o menu oferece:

- **Novo esquema** e **Excluir esquema**
- **Excluir view** e **Excluir objeto**
- **Atualizar dados da view** (view materializada; quem a lê espera até terminar)
- **Alterar sequência**: incremento, mínimo, máximo, cache, próximo valor e ciclo
- **Editar definição**: abre o texto do objeto no editor

Para criar, use os itens **Nova sequência**, **Nova função** ou **Novo procedimento** das pastas. Rotinas sobrecarregadas (mesmo nome) precisam ser alteradas pelo editor.

## Vacuum {#vacuum}

**Vacuum de tabela** e **Vacuum do banco de dados** existem no PostgreSQL e no DuckDB; no SQLite, só o do banco. No DuckDB, atualiza apenas estatísticas.

## Pastas do servidor {#pastas-servidor}

Abaixo da conexão podem aparecer **Bancos de dados**, **Informações do sistema** e **Administrar**. Dê duplo clique num item (ou use **Propriedades**) para ver os detalhes e a definição. **Novo...** no menu da pasta cria o objeto quando o banco permite; **Ver script** mostra o comando e **Confirmar e executar** o roda. Alguns comandos só podem ser copiados (**Copiar comando**) e executados no servidor.

**Administrar** › **Tarefas** guarda um script ou um caminho de backup. Uma tarefa roda só quando você a abre; não há agendamento.

Para criar um banco, use **Novo banco...** (ou a pasta **Bancos de dados**), quando houver.

## Usuários e permissões {#usuarios}

A pasta **Segurança**, com **Usuários** e **Papéis**, aparece onde o banco oferece (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird e outros). Use **Novo usuário...** ou **Novo papel...** no menu da pasta, ou dê duplo clique num item.

A tela tem **Geral**, **Membro de**, **Membros** e **Privilégios**. Cada campo tem uma explicação. O fluxo é:

1. Preencha os campos e clique em **Salvar**. O aplicativo mostra o SQL em **Alterações pendentes**, com a senha escondida.
2. Confira em **Ver SQL**.
3. Clique em **Aplicar**, ou **Descartar**.

Para conceder, escolha o privilégio e o objeto em **Conceder uma permissão**; para retirar, selecione a linha e clique em **Revogar o selecionado**. Nos comandos, uma falha no meio pode deixar a mudança parcial. O aplicativo alerta se você está mudando o seu próprio acesso, o `PUBLIC` ou o último superusuário. Se trocar a senha da própria conexão, ele pergunta se deve atualizar a senha salva.

O grupo `PUBLIC` é somente leitura. SQLite e DuckDB não têm usuários.
