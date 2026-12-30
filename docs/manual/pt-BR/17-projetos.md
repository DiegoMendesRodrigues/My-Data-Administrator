# Projetos, favoritos, marcadores, Git e GitHub {#projetos}

Um projeto é uma pasta sua com scripts, modelos e documentos. O arquivo `mda-project.json` guarda referências às conexões por apelido, sem endereço, usuário nem senha.

## Criar e abrir um projeto {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Projeto** › **Novo projeto**: informe o **Nome do projeto** e a **Pasta do projeto**. São criados o `mda-project.json`, as pastas `Scripts`, `Modelos` e `Documentos`, o `.gitignore` e o `.gitattributes`.
- **Projeto** › **Abrir pasta como projeto** abre uma pasta existente.
- **Projeto** › **Fechar projeto** fecha o projeto atual.
- **Projeto** › **Mostrar o painel Projeto** ({key:showProject}) abre a aba **Projeto** no painel.

No painel há **Novo script**, **Nova pasta**, **Abrir**, **Renomear**, **Duplicar**, **Excluir** e **Copiar caminho relativo**. Excluir um arquivo que não está num commit não pode ser desfeito. **Remover da lista** esquece o projeto sem apagar a pasta.

Scripts abrem e são editados mesmo sem conexão. Para ligar o projeto a uma conexão sua, use **Adicionar conexão...** e **Definir conexão...**. O apelido é publicado com o projeto: não use nomes de servidores. Links simbólicos não são abertos.

## Favoritos {#favoritos}
<!-- covers: addFavorite -->

Selecione uma tabela, view ou coleção e use **Projeto** › **Adicionar aos favoritos** ({key:addFavorite}), ou o item no menu da árvore. Favoritos aparecem no painel Projeto e podem ser organizados em pastas. Ficam só neste computador.

## Marcadores {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Marcadores guardam linhas de um script salvo do projeto. Use **Alternar marcador** ({key:toggleBookmark}), **Próximo marcador** ({key:nextBookmark}) e **Marcador anterior** ({key:previousBookmark}), ou clique ao lado da linha.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

O aplicativo usa o Git instalado no computador (versão 2.34 ou mais nova). Se não for achado, indique a **Pasta do programa do Git**. Abra a página em **Projeto** › **Git** ({key:pageGit}).

- **Iniciar repositório Git** cria um repositório na pasta do projeto.
- Em **Alterações**, use **Adicionar** ou **Adicionar tudo** para levar ao **No stage**; **Retirar** tira. **Descartar** perde as alterações, após confirmação.
- **Diferenças** mostra o que mudou e **Histórico** os commits, com **Restaurar esta versão**.
- Escreva **O que mudou** e faça o commit (**Projeto** › **Git: Commit**). **Commit e enviar** faz os dois.
- **Projeto** › **Buscar**, **Receber** e **Enviar** sincronizam com o remoto. O remoto é https ou SSH, sem senha no endereço (**Adicionar remoto**).
- Em **Branches**, crie, troque, mescle ou exclua (só os já mesclados). Em conflitos, escolha **Usar a minha versão** ou **Usar a versão recebida**, **Marcar como resolvido** e **Concluir a mesclagem**, ou **Desfazer a mesclagem**.

Antes de publicar, o aplicativo procura senhas, credenciais e dados nos arquivos e pede confirmação; essa checagem reduz enganos, mas não garante. Ele não força envios nem faz rebase, não executa hooks e nunca pede sua senha: use o Git Credential Manager ou o agente SSH. Se a configuração do repositório mandar executar programas, o Git do projeto fica desligado, até você usar **Confiar na configuração** (só se você mesmo a criou).

## Clonar um repositório {#clonar}
<!-- covers: cloneRepository -->

**Projeto** › **Clonar repositório**: informe o **Endereço do repositório** e uma **Pasta de destino** nova ou vazia, confira o resumo e clique em **Gravar arquivos**. O repositório é aberto como projeto.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Projeto** › **GitHub** conecta sua conta com um **Token pessoal do GitHub**, guardado no cofre do sistema. O token serve só para a API: clonar e enviar usam as suas credenciais de Git ou SSH.

Você pode listar e filtrar repositórios, **Criar repositório**, **Renomear**, salvar a descrição, mudar a branch padrão, **Tornar privado** ou **Tornar público**, **Arquivar**, **Excluir repositório** (digitando o nome completo) e **Ligar ao projeto aberto**. Cada alteração pede confirmação. **Remover conta** apaga o token; revogue-o também no site. Esta parte ainda não foi testada contra o GitHub real.
