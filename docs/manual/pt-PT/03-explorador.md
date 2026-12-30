# O explorador de objetos {#explorador}

O painel **Ligações** é uma árvore: grupos, ligações e, dentro de cada ligação aberta, os objetos da base de dados. Uma ligação ativa é assinalada com um ponto verde. Expandir uma ligação fechada estabelece a ligação.

![A árvore de ligações aberta](shot:explorer-tree)

## O que aparece na árvore {#arvore}

Consoante a base de dados, vê pastas como **Tabelas**, **Views**, **Views materializadas**, **Coleções**, **Índices**, **Funções**, **Procedimentos**, **Sequências**, **Triggers**, **Sinónimos**, **Pacotes**, **Tipos de dados** e **Tabelas estrangeiras**. Algumas bases de dados organizam tudo dentro de **Esquemas**. Dentro de uma tabela há **Colunas**, **Chaves**, **Chaves estrangeiras**, **Índices** e **Triggers**.

No PostgreSQL e no SQL Server, a pasta **Bases de dados** permite abrir outras bases de dados do servidor. Cada base de dados aberta é uma sessão própria.

As listas muito grandes mostram apenas os primeiros objetos e avisam. Uma pasta vazia pode significar que o utilizador não tem permissão para ver os objetos.

## Ações na ligação {#menu-conexao}

Clique com o botão direito numa ligação para:

- **Editor SQL**: abre o editor na sessão. Um duplo clique numa ligação ativa faz o mesmo.
- **Nova ligação…**, **Editar ligação...** e **Mudar o nome**.
- **Ligar**, **Desligar** e **Atualizar**.
- **Testar**, **Duplicar** e **Eliminar**.
- **Importar dados...**, **Pesquisar na base de dados...** e **Comparar/Migrar**.
- **Vacuum da base de dados**, quando a base de dados o oferece.
- **Filtro...**: escolhe as ligações que aparecem no painel. As ligações abertas continuam visíveis.
- **Limpar filtros**: remove o filtro.

## Atualizar a árvore {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

Com o foco no painel, {key:refreshConnection} volta a ler a ligação selecionada. Na pasta **Tabelas**, {key:refreshTables} ou o item **Atualizar** voltam a ler as tabelas.

## Grupos {#grupos}

Os grupos organizam as ligações. O clique direito num grupo ou numa área vazia do painel oferece:

- **Criar um grupo**
- **Mudar o nome** e **Eliminar grupo**
- **Gerir os grupos**, que lista os grupos com a quantidade de ligações
- **Filtro...** e **Limpar filtros**, para escolher os grupos que aparecem

Para mover uma ligação, arraste-a até ao grupo pretendido. O grupo também pode ser indicado no separador **Avançado** da ligação.

## A pasta Tabelas {#pasta-tabelas}

No clique direito da pasta **Tabelas**:

- **Editor SQL**
- **Criar nova tabela...**
- **Ver todas as tabelas**
- **Filtro...**: marque as tabelas que devem aparecer; a escolha vale enquanto a sessão estiver aberta
- **Limpar filtros**
- **Ver modelo** (consulte [Modelação](#modelagem))
- **Importar dados...** e **Transferir tabelas...**
- **Atualizar**

Quando há um filtro, a pasta mostra um ícone e a contagem, como (3 de 5).

As outras pastas têm menus semelhantes, com **Criar um novo índice**, **Criar uma nova view** e outros itens consoante o tipo.

## O menu de uma tabela {#menu-tabela}

O clique direito numa tabela apresenta:

- **Adicionar aos favoritos** (consulte [Favoritos](#favoritos))
- **Abrir dados**: mostra as linhas na grelha. Um duplo clique numa tabela, view ou coleção faz o mesmo.
- **Gerar SQL**, com **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** e **DDL**. O texto vai para o editor; nada é executado.
- **Editar...**, com **Colunas**, **Chaves**, **Chaves estrangeiras**, **Referências**, **Índices** e **Triggers** (consulte [Ecrã de tabela](#tela-tabela))
- **Ver modelo**, **Exportar dados...**, **Importar dados...**, **Gerar dados fictícios...**, **Comparar dados com...** e **Transferir tabelas...**
- **Copiar**, **Colar**, **Mudar o nome**, **Esvaziar tabela**, **Eliminar tabela** e **Vacuum da tabela**

Nas colunas há **Ver coluna**. Nas views, **Eliminar view**. Alguns objetos oferecem **Editar definição**, **Alterar sequência**, **Atualizar dados da view** e **Eliminar objeto**. Os itens que a base de dados não suporta não aparecem.

## Favoritos, marcadores e projeto no painel {#painel-projeto}

O separador **Projeto** do painel de navegação mostra o projeto aberto, os respetivos ficheiros, favoritos e marcadores. Consulte [Projetos e Git](#projetos).
