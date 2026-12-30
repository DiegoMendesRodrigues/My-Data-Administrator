# Bem-vindo ao My Data Administrator {#introducao}

O My Data Administrator é um aplicativo de computador para trabalhar com bancos de dados. Com ele você conecta a um banco, explora as tabelas, escreve e executa comandos SQL, altera dados, importa e exporta arquivos, desenha o diagrama das tabelas, acompanha o servidor e muito mais.

O aplicativo é de código aberto (licença Apache 2.0) e roda no Windows 11 e no Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora). Ele funciona só no seu computador: não há servidor central nem conta obrigatória.

Este manual é para quem nunca usou o aplicativo.

## A janela do manual {#janela-manual}
<!-- covers: userManual -->

Abra o manual em **Ajuda** › **Manual do usuário** ({key:userManual}). Ele aparece em uma janela própria, no idioma da interface.

- À esquerda, o **Sumário** lista capítulos e seções. Clique em um item para ir até ele.
- O campo **Procurar no manual (Ctrl+F)**, embaixo, busca no manual inteiro, sem diferenciar maiúsculas nem acentos. Use **Anterior** e **Próxima** (ou F3) para percorrer as ocorrências.
- Os textos em destaque de ligação levam a outra seção.
- **Fechar** fecha a janela.

## Como ler este manual {#como-ler}

- Nomes de menus, botões e opções aparecem em negrito, como **Arquivo** › **Preferências**.
- As teclas mostradas são as configuradas no seu aplicativo. Se você mudar um atalho, o manual mostra a tecla nova.
- Os exemplos usam um banco SQLite de demonstração, descrito adiante.
- Nem toda função existe em todo banco. O que o seu banco não oferece fica desabilitado, escondido ou com uma explicação na tela. O [apêndice](#apendice) resume o que cada banco permite.

## Primeiros passos {#primeiros-passos}

1. Abra o aplicativo. A janela abre maximizada, com a área central vazia.
2. Crie uma conexão em **Banco de Dados** › **Nova conexão…**. Veja [Conexões](#conexoes).
3. No painel **Conexões**, à esquerda, expanda a conexão para ver os objetos do banco.
4. Abra um editor SQL e execute um comando. Veja [Editor SQL](#editor-sql).

## O banco de demonstração {#banco-demo}

Os exemplos usam um pequeno banco de uma loja fictícia, com estas tabelas:

- `clientes` (id, nome, cidade, criado_em)
- `produtos` (id, nome, preco, estoque)
- `pedidos` (id, cliente_id, data, total)
- `itens_pedido` (pedido_id, produto_id, quantidade, preco)

Há também a view `vw_pedidos_por_cliente` e dois índices. O script completo está no arquivo `demo.sql`, que acompanha este manual.

Para criar o banco:

1. Use **Banco de Dados** › **Novo banco SQLite…** e escolha onde salvar o arquivo.
2. Salve a conexão que o aplicativo abre para o banco novo, com o nome que quiser (por exemplo, Loja).
3. Abra um editor SQL nessa conexão, cole o conteúdo de `demo.sql` e execute o script inteiro com {key:executeScript}.
4. Atualize a árvore para ver as tabelas.
