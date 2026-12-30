# Bem-vindo ao My Data Administrator {#introducao}

O My Data Administrator é uma aplicação de computador para trabalhar com bases de dados. Com ela, liga-se a uma base de dados, explora as tabelas, escreve e executa comandos SQL, altera dados, importa e exporta ficheiros, desenha o diagrama das tabelas, acompanha o servidor e muito mais.

A aplicação é de código aberto (licença Apache 2.0) e é executada no Windows 11 e no Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora). Funciona apenas no seu computador: não há servidor central nem conta obrigatória.

Este manual destina-se a quem nunca utilizou a aplicação.

## A janela do manual {#janela-manual}
<!-- covers: userManual -->

Abra o manual em **Ajuda** › **Manual do utilizador** ({key:userManual}). Aparece numa janela própria, no idioma da interface.

- À esquerda, o **Índice** lista capítulos e secções. Clique num item para ir até ele.
- O campo **Procurar no manual (Ctrl+F)**, em baixo, pesquisa em todo o manual, sem distinguir maiúsculas nem acentos. Utilize **Anterior** e **Seguinte** (ou F3) para percorrer as ocorrências.
- Os textos destacados como hiperligação levam a outra secção.
- **Fechar** fecha a janela.

## Como ler este manual {#como-ler}

- Os nomes de menus, botões e opções aparecem a negrito, como **Ficheiro** › **Preferências**.
- As teclas apresentadas são as configuradas na sua aplicação. Se mudar um atalho, o manual mostra a tecla nova.
- Os exemplos utilizam uma base de dados SQLite de demonstração, descrita mais à frente.
- Nem todas as funções existem em todas as bases de dados. O que a sua base de dados não oferece fica desativado, oculto ou com uma explicação no ecrã. O [apêndice](#apendice) resume o que cada base de dados permite.

## Primeiros passos {#primeiros-passos}

1. Abra a aplicação. A janela abre maximizada, com a área central vazia.
2. Crie uma ligação em **Base de Dados** › **Nova ligação…**. Consulte [Ligações](#conexoes).
3. No painel **Ligações**, à esquerda, expanda a ligação para ver os objetos da base de dados.
4. Abra um editor SQL e execute um comando. Consulte [Editor SQL](#editor-sql).

## A base de dados de demonstração {#banco-demo}

Os exemplos utilizam uma pequena base de dados de uma loja fictícia, com estas tabelas:

- `clientes` (id, nome, cidade, criado_em)
- `produtos` (id, nome, preco, stock)
- `encomendas` (id, cliente_id, data, total)
- `linhas_encomenda` (encomenda_id, produto_id, quantidade, preco)

Existe também a view `vw_encomendas_por_cliente` e dois índices. O script completo está no ficheiro `demo.sql`, que acompanha este manual.

Para criar a base de dados:

1. Utilize **Base de Dados** › **Nova base de dados SQLite…** e escolha onde guardar o ficheiro.
2. Guarde a ligação que a aplicação abre para a nova base de dados, com o nome que quiser (por exemplo, Loja).
3. Abra um editor SQL nessa ligação, cole o conteúdo de `demo.sql` e execute o script completo com {key:executeScript}.
4. Atualize a árvore para ver as tabelas.
