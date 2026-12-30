# Projetos, favoritos, marcadores, Git e GitHub {#projetos}

Um projeto é uma pasta sua com scripts, modelos e documentos. O ficheiro `mda-project.json` guarda referências às ligações por alias, sem endereço, utilizador nem palavra-passe.

## Criar e abrir um projeto {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Projeto** › **Novo projeto**: indique o **Nome do projeto** e a **Pasta do projeto**. São criados o `mda-project.json`, as pastas `Scripts`, `Modelos` e `Documentos`, o `.gitignore` e o `.gitattributes`.
- **Projeto** › **Abrir pasta como projeto** abre uma pasta existente.
- **Projeto** › **Fechar projeto** fecha o projeto atual.
- **Projeto** › **Mostrar o painel Projeto** ({key:showProject}) abre o separador **Projeto** no painel.

No painel há **Novo script**, **Nova pasta**, **Abrir**, **Mudar o nome**, **Duplicar**, **Eliminar** e **Copiar caminho relativo**. Eliminar um ficheiro que não está num commit não pode ser anulado. **Remover da lista** esquece o projeto sem apagar a pasta.

Os scripts abrem-se e editam-se mesmo sem ligação. Para associar o projeto a uma ligação sua, utilize **Adicionar ligação...** e **Definir ligação...**. O alias é publicado com o projeto: não utilize nomes de servidores. As ligações simbólicas não são abertas.

## Favoritos {#favoritos}
<!-- covers: addFavorite -->

Selecione uma tabela, view ou coleção e utilize **Projeto** › **Adicionar aos favoritos** ({key:addFavorite}), ou o item no menu da árvore. Os favoritos aparecem no painel Projeto e podem ser organizados em pastas. Ficam apenas neste computador.

## Marcadores {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Os marcadores guardam linhas de um script guardado do projeto. Utilize **Alternar marcador** ({key:toggleBookmark}), **Marcador seguinte** ({key:nextBookmark}) e **Marcador anterior** ({key:previousBookmark}), ou clique ao lado da linha.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

A aplicação utiliza o Git instalado no computador (versão 2.34 ou mais recente). Se não for encontrado, indique a **Pasta do programa Git**. Abra a página em **Projeto** › **Git** ({key:pageGit}).

- **Iniciar repositório Git** cria um repositório na pasta do projeto.
- Em **Alterações**, utilize **Adicionar** ou **Adicionar tudo** para levar ao **No stage**; **Retirar** remove. **Descartar** perde as alterações, após confirmação.
- **Diferenças** mostra o que mudou e **Histórico** os commits, com **Restaurar esta versão**.
- Escreva **O que mudou** e faça o commit (**Projeto** › **Git: Commit**). **Commit e enviar** faz as duas coisas.
- **Projeto** › **Obter**, **Receber** e **Enviar** sincronizam com o remoto. O remoto é https ou SSH, sem palavra-passe no endereço (**Adicionar remoto**).
- Em **Ramos**, crie, mude, funda ou elimine (apenas os já fundidos). Em conflitos, escolha **Utilizar a minha versão** ou **Utilizar a versão recebida**, **Marcar como resolvido** e **Concluir a fusão**, ou **Anular a fusão**.

Antes de publicar, a aplicação procura palavras-passe, credenciais e dados nos ficheiros e pede confirmação; esta verificação reduz enganos, mas não dá garantias. Não força envios nem faz rebase, não executa hooks e nunca pede a sua palavra-passe: utilize o Git Credential Manager ou o agente SSH. Se a configuração do repositório mandar executar programas, o Git do projeto fica desativado, até utilizar **Confiar na configuração** (apenas se a tiver criado).

## Clonar um repositório {#clonar}
<!-- covers: cloneRepository -->

**Projeto** › **Clonar repositório**: indique o **Endereço do repositório** e uma **Pasta de destino** nova ou vazia, verifique o resumo e clique em **Gravar ficheiros**. O repositório é aberto como projeto.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Projeto** › **GitHub** liga a sua conta com um **Token pessoal do GitHub**, guardado no cofre do sistema. O token serve apenas para a API: clonar e enviar utilizam as suas credenciais de Git ou SSH.

Pode listar e filtrar repositórios, **Criar repositório**, **Mudar o nome**, guardar a descrição, mudar o ramo predefinido, **Tornar privado** ou **Tornar público**, **Arquivar**, **Eliminar repositório** (escrevendo o nome completo) e **Associar ao projeto aberto**. Cada alteração pede confirmação. **Remover conta** apaga o token; revogue-o também no site. Esta parte ainda não foi testada contra o GitHub real.
