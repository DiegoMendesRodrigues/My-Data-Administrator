# O explorador de objetos {#explorador}

O painel **Conexões** é uma árvore: grupos, conexões e, dentro de cada conexão aberta, os objetos do banco. Uma conexão conectada é marcada com um ponto verde. Expandir uma conexão fechada conecta.

![A árvore de conexões aberta](shot:explorer-tree)

## O que aparece na árvore {#arvore}

Conforme o banco, você vê pastas como **Tabelas**, **Views**, **Views materializadas**, **Coleções**, **Índices**, **Funções**, **Procedimentos**, **Sequências**, **Triggers**, **Sinônimos**, **Pacotes**, **Tipos de dados** e **Tabelas estrangeiras**. Alguns bancos organizam tudo dentro de **Esquemas**. Dentro de uma tabela há **Colunas**, **Chaves**, **Chaves estrangeiras**, **Índices** e **Triggers**.

No PostgreSQL e no SQL Server, a pasta **Bancos de dados** permite abrir outros bancos do servidor. Cada banco aberto é uma sessão própria.

Listas muito grandes mostram só os primeiros objetos e avisam. Uma pasta vazia pode significar que o usuário não tem permissão para ver os objetos.

## Ações na conexão {#menu-conexao}

Clique com o botão direito em uma conexão para:

- **Editor SQL**: abre o editor na sessão. Duplo clique numa conexão conectada faz o mesmo.
- **Nova conexão…**, **Editar conexão...** e **Renomear**.
- **Conectar**, **Desconectar** e **Atualizar**.
- **Testar**, **Duplicar** e **Excluir**.
- **Importar dados...**, **Buscar no banco...** e **Comparar/Migrar**.
- **Vacuum do banco de dados**, quando o banco oferece.
- **Filtro...**: escolhe quais conexões aparecem no painel. Conexões abertas continuam visíveis.
- **Limpar Filtros**: remove o filtro.

## Atualizar a árvore {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

Com o foco no painel, {key:refreshConnection} lê de novo a conexão selecionada. Na pasta **Tabelas**, {key:refreshTables} ou o item **Atualizar** lê de novo as tabelas.

## Grupos {#grupos}

Os grupos organizam as conexões. O clique direito num grupo ou numa área vazia do painel oferece:

- **Criar um Grupo**
- **Renomear** e **Excluir Grupo**
- **Gerenciar os Grupos**, que lista os grupos com a quantidade de conexões
- **Filtro...** e **Limpar Filtros**, para escolher quais grupos aparecem

Para mover uma conexão, arraste-a até o grupo desejado. O grupo também pode ser informado na aba **Avançado** da conexão.

## A pasta Tabelas {#pasta-tabelas}

No clique direito da pasta **Tabelas**:

- **Editor SQL**
- **Criar nova tabela...**
- **Ver todas as tabelas**
- **Filtro...**: marque as tabelas que devem aparecer; a escolha vale enquanto a sessão estiver aberta
- **Limpar Filtros**
- **Visualizar Modelo** (veja [Modelagem](#modelagem))
- **Importar dados...** e **Transferir tabelas...**
- **Atualizar**

Quando há filtro, a pasta mostra um ícone e a contagem, como (3 de 5).

As outras pastas têm menus parecidos, com **Criar um novo Índice**, **Criar uma nova View** e outros itens conforme o tipo.

## O menu de uma tabela {#menu-tabela}

O clique direito numa tabela traz:

- **Adicionar aos favoritos** (veja [Favoritos](#favoritos))
- **Abrir dados**: mostra as linhas na grade. Duplo clique numa tabela, view ou coleção faz o mesmo.
- **Gerar SQL**, com **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** e **DDL**. O texto vai para o editor; nada é executado.
- **Editar...**, com **Colunas**, **Chaves**, **Chaves Estrangeiras**, **Referências**, **Índices** e **Triggers** (veja [Tela de tabela](#tela-tabela))
- **Visualizar Modelo**, **Exportar dados...**, **Importar dados...**, **Gerar dados fictícios...**, **Comparar dados com...** e **Transferir tabelas...**
- **Copiar**, **Colar**, **Renomear**, **Esvaziar tabela**, **Excluir tabela** e **Vacuum de tabela**

Em colunas há **Visualizar coluna**. Em views, **Excluir view**. Alguns objetos oferecem **Editar definição**, **Alterar sequência**, **Atualizar dados da view** e **Excluir objeto**. Os itens que o banco não suporta não aparecem.

## Favoritos, marcadores e projeto no painel {#painel-projeto}

A aba **Projeto** do painel de navegação mostra o projeto aberto, seus arquivos, favoritos e marcadores. Veja [Projetos e Git](#projetos).
