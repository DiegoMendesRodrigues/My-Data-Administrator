# Administração e objetos da base de dados {#administracao}

Criar, alterar e eliminar tabelas, índices e outros objetos, sem escrever SQL. Todas as ações mostram o comando antes de o executar e exigem confirmação.

## Criar uma tabela {#tela-tabela}
<!-- covers: newTable -->

No clique direito da pasta **Tabelas**, escolha **Criar nova tabela...** ({key:newTable}).

![O ecrã de nova tabela](shot:admin-create-table)

No topo ficam o **Nome da tabela**, a **Descrição da tabela** (nem todas as bases de dados a guardam) e, quando existir, o tipo. Os separadores são:

- **Colunas**: **Nome da coluna**, **Tipo de dados**, **Comprimento**, **Não nulo**, **Incremento automático**, **Chave primária**, **Predefinição** e **Descrição**
- **Chaves**: chaves únicas compostas e restrições `CHECK`
- **Chaves estrangeiras**: colunas, **Tabela de destino**, colunas de destino, **Ao eliminar** e **Ao atualizar**
- **Índices**: nome, colunas e **Única**
- **Referências**: chaves de outras tabelas que apontam para esta
- **Triggers**: abre um modelo no editor
- **DDL**: o comando, atualizado à medida que preenche
- **Virtual**: itens que existem apenas na aplicação e não são guardados ao fechar o separador

Clique em **Guardar**, verifique o comando e utilize **Confirmar e criar**. **Reverter** descarta o que alterou. Se a criação parar a meio, a aplicação indica quantos passos foram aplicados.

## Alterar uma tabela {#alterar-tabela}

No menu da tabela, **Editar...** abre o mesmo ecrã no separador escolhido. Ao guardar, verifique os comandos e utilize **Confirmar e executar**. Em alguns casos, o ecrã recusa alterações que perderiam informação (por exemplo, um índice parcial) e pede o editor SQL.

As bases de dados sem suporte para este ecrã mostram o aviso. O Firebird não permite mudar o nome das tabelas, e no SQLite algumas alterações de coluna não são possíveis.

## Copiar e colar tabela {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Selecione a tabela e utilize {key:copyTable}; selecione o destino e utilize {key:pasteTable} (ou **Copiar** e **Colar** no menu). A janela **Colar tabela** pede o **Nome da nova tabela**, permite **Copiar também os dados** e mostra o comando em **Verificar comando**. As chaves estrangeiras não são copiadas.

## Mudar o nome, esvaziar e eliminar {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Mudar o nome** ({key:renameTable}): não atualiza as views nem os procedimentos que utilizam a tabela.
- **Esvaziar tabela**: apaga as linhas e mantém a tabela. No SQLite e no Firebird é um `DELETE`, que dispara triggers.
- **Eliminar tabela** ({key:dropTable}): apaga a tabela e os dados.

Os três mostram a janela com o **Script que será executado** e pedem **Executar**. Num perfil só de leitura, a ação é bloqueada. No MySQL e noutros, a base de dados confirma a instrução de imediato: não há forma de anular.

## Esquemas, views e outros objetos {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Consoante a base de dados, o menu oferece:

- **Novo esquema** e **Eliminar esquema**
- **Eliminar view** e **Eliminar objeto**
- **Atualizar dados da view** (view materializada; quem a ler aguarda até terminar)
- **Alterar sequência**: incremento, mínimo, máximo, cache, próximo valor e ciclo
- **Editar definição**: abre o texto do objeto no editor

Para criar, utilize os itens **Nova sequência**, **Nova função** ou **Novo procedimento** das pastas. As rotinas sobrecarregadas (com o mesmo nome) têm de ser alteradas através do editor.

## Vacuum {#vacuum}

**Vacuum da tabela** e **Vacuum da base de dados** existem no PostgreSQL e no DuckDB; no SQLite, apenas o da base de dados. No DuckDB, atualiza apenas as estatísticas.

## Pastas do servidor {#pastas-servidor}

Por baixo da ligação podem aparecer **Bases de dados**, **Informações do sistema** e **Administrar**. Faça duplo clique num item (ou utilize **Propriedades**) para ver os detalhes e a definição. **Novo...** no menu da pasta cria o objeto quando a base de dados o permite; **Ver script** mostra o comando e **Confirmar e executar** executa-o. Alguns comandos só podem ser copiados (**Copiar comando**) e executados no servidor.

**Administrar** › **Tarefas** guarda um script ou um caminho de cópia de segurança. Uma tarefa só é executada quando a abre; não há agendamento.

Para criar uma base de dados, utilize **Nova base de dados...** (ou a pasta **Bases de dados**), quando existir.

## Utilizadores e permissões {#usuarios}

A pasta **Segurança**, com **Utilizadores** e **Papéis**, aparece onde a base de dados a oferece (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird e outras). Utilize **Novo utilizador...** ou **Novo papel...** no menu da pasta, ou faça duplo clique num item.

O ecrã tem **Geral**, **Membro de**, **Membros** e **Privilégios**. Cada campo tem uma explicação. O fluxo é:

1. Preencha os campos e clique em **Guardar**. A aplicação mostra o SQL em **Alterações pendentes**, com a palavra-passe oculta.
2. Verifique em **Ver SQL**.
3. Clique em **Aplicar**, ou em **Descartar**.

Para conceder, escolha o privilégio e o objeto em **Conceder uma permissão**; para retirar, selecione a linha e clique em **Revogar o selecionado**. Nos comandos, uma falha a meio pode deixar a alteração parcial. A aplicação alerta se estiver a alterar o seu próprio acesso, o `PUBLIC` ou o último superutilizador. Se alterar a palavra-passe da própria ligação, pergunta se deve atualizar a palavra-passe guardada.

O grupo `PUBLIC` é só de leitura. O SQLite e o DuckDB não têm utilizadores.
