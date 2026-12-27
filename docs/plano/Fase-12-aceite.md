# Fase 12 — Projetos, favoritos, marcadores e Git: aceite manual

Situação: **pendente**. O código está pronto e os testes automatizados passam no Windows. O que segue precisa de pessoa, máquina ou servidor real.

## Já coberto por testes automatizados (Windows, Git 2.56)

- Caminhos hostis nos arquivos do projeto e arquivo do projeto sem dados do servidor.
- Repositório-armadilha: hooks do repositório e chaves de configuração que executam programas não rodam.
- Dois clones locais: envio, envio recusado, conflito resolvido, renomeação com nome acentuado.
- Segredo plantado apontado e commit recusado quando o stage muda.
- Telas: projeto, favorito, marcador, stage, commit, histórico e branches (sem leitor de tela).

## Roteiro manual

| # | Passo | Esperado | Resultado |
|---|---|---|---|
| 1 | Clonar por HTTPS com o Git Credential Manager (GitHub, GitLab, Bitbucket) | Resumo antes de gravar; projeto aberto | |
| 2 | Clonar, receber e enviar por SSH com a chave no agente | Sem janela presa; erro claro se a chave faltar | |
| 3 | Servidor SSH nunca acessado | Mensagem pede conectar pelo terminal e conferir a impressão digital | |
| 4 | Cancelar o clone de um repositório grande | Nenhuma pasta temporária fica | |
| 5 | Máquina sem Git; Git antigo no Linux | Aviso e campo para a pasta; o resto do projeto funciona | |
| 6 | Pasta de outro usuário | Git recusa com a orientação de `safe.directory` | |
| 7 | Commit assinado configurado pelo usuário | Assina ou falha com mensagem, sem travar | |
| 8 | Repositório com Git LFS | Envio recusado; arquivos LFS não são baixados no clone | |
| 9 | Editar um script em outro programa | Aba sem alterações é recarregada após operação do Git; aba alterada avisa antes de sobrescrever | |
| 10 | Conflito real de conteúdo, de exclusão e em `mda-project.json` | Resolvido na tela | |
| 11 | Plantar um token e uma senha em um script e enviar | Apontados com arquivo e linha, sem mostrar o valor | |
| 12 | NVDA e Orca: painel Projeto, página Git, lista de marcadores | Tudo alcançável por teclado e anunciado; a margem de marcadores pode não ser anunciada | |
| 13 | Temas claro e escuro, escalas, inglês | Sem texto cortado nem chave sem tradução | |
| 14 | Linux em X11 e Wayland, com `secret-tool` e agente SSH | Mesmo comportamento; repositório-armadilha no Git da distribuição | |

## Desvios do plano

- "Novo projeto" é um formulário no painel, sem `ProjectWindow`; o repositório Git é iniciado pela página Git.
- O clone é um formulário na página Git, sem `CloneWindow`, e não pede nome: o projeto usa o nome do arquivo do projeto ou da pasta.
- A pasta do programa do Git é escolhida na página Git quando ele não é encontrado, e não nas Preferências.
- Só tabelas, views e coleções podem ser favoritos.
- O progresso das operações do Git aparece na linha de estado, com barra indeterminada, sem o `OperationPanel` nem percentual calculado.
- A verificação do que será publicado não lê as mensagens de commit.
- A verificação antes do envio junta os achados na mesma confirmação, sem um diálogo próprio para segredos; a de commit só pergunta quando há achados.
- Marcar um conflito como resolvido com marcas no arquivo é sempre recusado, sem a opção de confirmar.
