# Fase 12: projetos e Git (Sprints 88 a 95)

**Estado:** aprovado em 27/12/2026 pelo responsável pelo produto, com as recomendações da seção 10, e **encerrado no código** (aceite manual em [Fase-12-aceite.md](Fase-12-aceite.md), pendente). Os ADRs [085](../ADR/ADR-MDA-085-projetos-favoritos-e-marcadores.md), [086](../ADR/ADR-MDA-086-integracao-git.md) e [087](../ADR/ADR-MDA-087-repositorio-nao-confiavel-e-publicacao.md) estão **aprovados**. "PoC" marca o que só um experimento confirma. As decisões pendentes estão na seção 10.

**Numeração:** a Fase 11 terminou na Sprint 87. A Fase 9 (Sprints 63 a 70) continua pendente e mantém seus números.

## 1. Objetivo e requisitos

Dar ao usuário uma pasta de trabalho (projeto) com scripts, modelos, favoritos e marcadores, e versioná-la com o Git instalado no computador, sem publicar segredos por engano e sem que um repositório baixado execute algo.

| Origem | O que diz | Onde é atendido |
|---|---|---|
| RF-MDA-060 (P2) | Integrar-se ao Git do sistema, sem distribuição própria | Sprints 91 a 94 |
| RF-MDA-061 (P2) | Versionar scripts, modelos e artefatos do projeto | Sprints 88 a 92 |
| EFT §5.13 | Histórico, diff, branches, conflitos, commit, pull, push; não misturar com sincronização de arquivos do aplicativo | Sprints 91 a 94 |
| EFT §5.1 | Organizar conexões por grupos, **projetos**, **favoritos** e ambientes | Sprints 89 e 90 |
| EFT §5.2 | Pesquisa, filtros, **favoritos** no explorador | Sprint 90 |
| EFT §22 | Entidades `QueryDocument`, `Workspace` e `FavoriteObject` | Seção 4 |
| EAS §16, POC-08; DADS §17 | Processo sem shell, limites de saída, cancelamento, sem tokens em argumentos ou logs, credenciais com o Git | Sprint 91 |
| RNF-MDA-003, 004, 006, 009, 010, 015; CA-MDA-010 e 012 | Segredos, privacidade, assíncrono, teclado, confirmação, idiomas, logs, limites de dependência | Todas |

**O que a EFT não cobre.** Não há `RF-MDA-*` para projetos nem para favoritos (só o texto dos módulos), e **marcadores em linhas de script não aparecem em nenhum documento**. Também não há critério de aceite sobre repositório não confiável. Proposta para uma EFT 1.4, com números hoje livres:

| Id proposto | Texto |
|---|---|
| RF-MDA-008 (P2) | O sistema DEVE organizar scripts, modelos e referências a conexões em projetos guardados em pastas do usuário. |
| RF-MDA-017 (P2) | O sistema DEVE permitir marcar objetos do banco como favoritos e abri-los pela lista. |
| RF-MDA-027 (P2) | O editor DEVE permitir marcar linhas de um script do projeto e navegar entre elas. |
| CA-MDA-016 | Abrir, clonar ou consultar um repositório não executa programa indicado pelo conteúdo dele. |
| CA-MDA-017 | Nenhum arquivo que o aplicativo cria no projeto contém servidor, usuário, senha ou token. |

O DADS §14.3 prevê `workspaces` e `workspace_items`, nunca criadas. O ADR-085 as substitui pelas tabelas da seção 4.

## 2. Como o DBeaver faz, e o que entra aqui

Marcação: **[doc]** conferido na documentação do DBeaver em 27/12/2026; **[nv]** conhecimento do planejador, não verificado.

| Tema | DBeaver | Aqui |
|---|---|---|
| Projeto | Pasta com as seções Connections, Bookmarks, Diagrams e Scripts; há um projeto ativo **[doc]**. Um projeto `General` já vem criado no workspace **[doc]** | v1: pasta com `Scripts/`, `Modelos/` e `Documentos/`, um projeto ativo. Sem projeto criado automaticamente |
| Conexões | Ficam dentro do projeto, em `.dbeaver/data-sources.json`; credenciais em `credentials-config.json`, cifrado **[doc]**. A chave padrão dessa cifra é conhecida **[nv]** | As conexões continuam globais, no banco local. O projeto guarda só um apelido |
| Scripts | Arquivos na pasta Scripts; o vínculo com a conexão fica em metadados do projeto **[nv]** | v1: igual, com o vínculo pelo apelido |
| Bookmarks | Atalhos para **objetos do banco**, em pastas, criados com Ctrl+Alt+Shift+D, abertos com duplo clique **[doc]** | v1, com o nome **Favoritos** |
| Marcador de linha | Herdado do editor de texto do Eclipse, na margem **[nv]** | v1, com o nome **Marcadores** |
| Ligar arquivo ou pasta externa; histórico local de arquivos | Existe **[doc]** | Não: ligação externa fura o limite da pasta. O Git cobre o histórico |
| Git: edição | Incluído nas edições pagas; na Community é uma extensão, baseada no EGit **[doc]** | Incluído, pelo executável do sistema |
| Compartilhar, clonar, stage, commit, push, pull, histórico, reset | Existe **[doc]** | v1, exceto `reset` de commits |
| Branches, comparação e conflitos | Delegados ao EGit **[doc]**, com comparação em três vias **[nv]** | v1: criar, trocar, mesclar e excluir branch local; conflito por arquivo ou no texto |
| Credenciais do remoto | Usuário e token digitados no diálogo **[doc]** | Nunca pedidos: ficam com o Git Credential Manager, o helper ou o agente SSH |

**Fica para depois:** diff lado a lado e mescla em três vias; stage por trecho; stash; tags; blame; renomear branch; favoritos compartilhados; exportar o projeto em ZIP; marcadores em script fora de projeto.

**Não faremos:** `push --force`, `reset --hard`, `rebase`, `cherry-pick` e reescrita de histórico (perda de trabalho difícil de desfazer; o terminal atende); submódulos (cada um é outro repositório não confiável); Git embutido ou LibGit2Sharp (RF-MDA-060); commit, pull ou push automáticos (EFT §5.13); telas de GitHub ou GitLab, como pull requests (outra API, com token próprio); execução automática de qualquer arquivo do projeto.

## 3. Experiência do usuário

### Painel esquerdo

O painel ganha duas abas no topo: **Conexões** (a de hoje, sem mudança) e **Projeto**. A escolha fica em `preferences`.

```
Projeto: Vendas  [▼]            [Git: main ↑2 ↓0]
├─ Scripts
│  ├─ relatorios/
│  └─ clientes.sql        M     PostgreSQL 1
├─ Modelos
│  └─ vendas.mdamodel.json
├─ Documentos
├─ Conexões do projeto
│  ├─ PostgreSQL 1  →  Vendas (homologação)
│  └─ Origem        →  não definida
├─ Favoritos
│  └─ Fechamento do mês/  public.pedidos
└─ Marcadores
   └─ clientes.sql:42  revisar filtro
```

- As pastas reais aparecem como estão no disco. As três últimas entradas são do aplicativo e têm ícone próprio.
- A situação Git é uma letra com dica e nome acessível, nunca só cor: `M` alterado, `A` novo no stage, `?` não versionado, `D` excluído, `C` conflito.
- Sem projeto aberto: `NoticeBox` e os botões **Novo projeto**, **Abrir pasta** e **Clonar repositório**.
- A lista é relida ao abrir, ao voltar o foco para a janela, depois de cada ação e em Atualizar. Não há observador de arquivos na v1.

### Menus e atalhos

Novo menu **Projeto**, entre Arquivo e Banco de Dados. Todo item tem ícone e entra no `ShortcutRegistry` (nova `ShortcutArea.Project`).

| Item | Id | Atalho | Ícone |
|---|---|---|---|
| Novo projeto | `newProject` | — | novo `IconProject` |
| Abrir pasta como projeto | `openProject` | — | `IconFolder` |
| Clonar repositório | `cloneRepository` | — | novo `IconGit` |
| Fechar projeto | `closeProject` | — | `IconClose` |
| Mostrar o painel Projeto | `showProject` | Ctrl+Shift+J | `IconProject` |
| Git: alterações | `pageGit` | Ctrl+Shift+G | `IconGit` |
| Git: commit, buscar, receber, enviar | `gitCommit`, `gitFetch`, `gitPull`, `gitPush` | — | novos `IconCommit`, `IconPull`, `IconPush`; `IconSync` |
| Adicionar aos favoritos | `addFavorite` | Ctrl+Shift+B | novo `IconStar` |
| Alternar marcador | `toggleBookmark` | Ctrl+Shift+K | novo `IconBookmark` |
| Próximo e anterior marcador | `nextBookmark`, `previousBookmark` | Alt+PageDown, Alt+PageUp | `IconNext`, `IconPrevious` |

Os atalhos passam em `ShortcutRegistry.IsAllowed` e nenhum está em uso hoje. A página **Git** entra também em Ferramentas e em Navegar > Ir para, como as demais.

Menus de contexto: **arquivo** (Abrir, Abrir com a conexão, Definir conexão, Renomear, Duplicar, Excluir, Copiar caminho relativo, Ver alterações, Histórico do arquivo); **pasta** (Novo script, Nova pasta, Renomear, Excluir, Atualizar); **conexão do projeto** (Definir conexão, Abrir, Renomear apelido, Remover); **favorito** (Abrir, Mover para a pasta, Renomear, Remover); **marcador** (Ir para, Renomear, Remover); **objeto na árvore de conexões** (Adicionar aos favoritos).

### Fluxos

1. **Novo projeto** (`ProjectWindow`): nome, pasta, "Iniciar repositório Git" (marcado se o Git existir). Mostra os arquivos que serão criados.
2. **Abrir pasta.** Sem `mda-project.json`, pergunta se pode criá-lo. Nada mais é alterado.
3. **Clonar** (`CloneWindow`): endereço, pasta de destino e nome. Barra de progresso com Cancelar. Antes de gravar os arquivos, mostra o resumo: quantidade, tamanho, links simbólicos, submódulos, nomes que o sistema não aceita.
4. **Abrir um script.** Vínculo definido: abre a sessão se for preciso (`EnsureSessionAsync`) e usa uma aba comum do workspace. Sem vínculo: abre a **página de texto**, que edita e salva sem conexão, com a ação "Escolher conexão e abrir". Abrir nunca executa.
5. **Favorito.** Duplo clique abre a sessão e a tabela, ou seleciona o objeto na árvore. Se não existe mais, avisa e oferece remover.
6. **Marcador.** Clique na margem ou atalho; o nome é opcional. Duplo clique abre o script na linha.
7. **Git** (página, três abas):
   - **Alterações:** listas "No stage" e "Fora do stage", diff do arquivo escolhido, mensagem, Commit e "Commit e enviar".
   - **Histórico:** 100 commits por página, do branch ou de um arquivo; os arquivos e o diff do commit; "Restaurar esta versão" grava o conteúdo no arquivo atual, com confirmação.
   - **Branches:** locais e remotos, criar, trocar, mesclar no atual, excluir local já mesclado.
   - O topo mostra branch, remoto, commits a enviar e a receber, e Buscar, Receber e Enviar.
8. **Conflitos.** Faixa "Mesclagem em andamento: 2 arquivos em conflito", com "Usar a minha versão", "Usar a versão recebida", "Editar", "Marcar como resolvido", "Concluir" e "Desfazer a mesclagem". Marcar como resolvido recusa arquivo que ainda tenha `<<<<<<<`, `=======` ou `>>>>>>>` no início de linha, salvo confirmação.

Toda operação Git usa o `OperationPanel`; clone, busca e envio leem a porcentagem que o Git informa. Resultado por `UserNotices` e `StatusLine`. Confirmação pela `ConfirmationBox`.

### Textos principais (pt-BR; o inglês entra junto)

| Situação | Texto |
|---|---|
| Enviar | "Enviar 3 commits de main para origin (github.com/empresa/vendas). Quem tiver acesso ao repositório verá os arquivos e o histórico. Apagar depois não garante a remoção." |
| Possível segredo | "Foram encontrados 2 possíveis segredos: Scripts/usuarios.sql, linha 12 (senha em comando). Se forem reais, volte e remova. Incluir mesmo assim?" |
| Possíveis dados | "Scripts/carga.sql tem 4.200 linhas de INSERT. Confirme que não são dados pessoais ou de clientes." |
| Descartar | "Descartar as alterações de 2 arquivos? O texto volta ao último commit e não pode ser recuperado." |
| Excluir arquivo | "Excluir clientes.sql do disco? Se ele não estiver em um commit, não pode ser recuperado." |
| Configuração bloqueada | "O Git está desligado neste projeto: a configuração dele manda executar programas (core.fsmonitor, filter.x.clean). Scripts e favoritos continuam funcionando." |
| Hooks | "Este repositório tem hooks (pre-commit). Eles não são executados pelo aplicativo." |
| Sem Git | "O Git não foi encontrado. Instale-o ou indique a pasta em Preferências. O restante do projeto funciona." |
| Dono diferente | "O Git recusou a pasta porque ela pertence a outro usuário. Se confia nela, adicione-a em safe.directory pelo terminal." |
| Autenticação | "O servidor recusou o acesso. Entre uma vez pelo Git Credential Manager ou carregue a chave no agente SSH e tente de novo." |
| Servidor SSH novo | "A identidade do servidor SSH ainda não é conhecida. Conecte uma vez pelo terminal e confira a impressão digital." |
| Receber sem avanço direto | "O seu branch e o remoto têm commits diferentes. Mesclar 2 commits recebidos com os seus 3?" |
| Envio recusado | "O remoto tem commits que você ainda não recebeu. Use Receber antes de enviar." |
| Aba alterada | "Há 2 scripts do projeto com alterações não salvas. Salve ou descarte antes de trocar de branch." |
| Arquivo mudou no disco | "clientes.sql mudou fora do aplicativo. Recarregar ou manter a sua versão?" |

## 4. Dados

### No disco (versionável)

```
Vendas/
├─ mda-project.json
├─ .gitignore          criado só se não existir
├─ .gitattributes      criado só se não existir: "* text=auto"
├─ Scripts/  Modelos/  Documentos/
```

```json
{
  "formatVersion": 1,
  "name": "Vendas",
  "connections": [
    { "alias": "Origem", "connectorId": "sqlserver" },
    { "alias": "PostgreSQL 1", "connectorId": "postgresql" }
  ],
  "scripts": [
    { "path": "Scripts/clientes.sql", "connection": "PostgreSQL 1" }
  ]
}
```

- JSON determinístico: UTF-8, LF, listas ordenadas, caminho relativo com `/`. Diffs pequenos e poucos conflitos.
- **Nunca contém** servidor, porta, usuário, banco, nome do perfil, caminho absoluto, ambiente nem GUID local. O apelido sugerido é o nome do conector com um número; o nome do perfil só entra se o usuário digitar, com o aviso de que será publicado.
- Limites de leitura: 1 MiB, profundidade 8, 100 conexões, 5.000 scripts. Versão maior que a conhecida abre somente para leitura. Arquivo inválido ou em conflito não impede de ver a pasta: a tela mostra o erro.
- `.gitignore` inicial: `*.db`, `*.sqlite*`, `*.duckdb`, `*.mdf`, `*.bak`, `*.dump`, `*.csv`, `*.tsv`, `*.xlsx`, `*.jsonl`, `*.parquet`, `*.env`, `*.pem`, `*.pfx`, `*.key`, `*.tmp`. O usuário pode editar.
- Pasta recusada como projeto: raiz do disco, pasta pessoal, pasta de dados do aplicativo e qualquer uma que a contenha (versionaria `mda.db`).

### No SQLite (migration `AddProjects`)

| Tabela | Colunas | Observação |
|---|---|---|
| `projects` | `id`, `name`, `root_path` (única), `opened_at_utc` | Id local: a mesma origem clonada duas vezes são dois projetos |
| `project_connections` | `project_id`, `alias`, `connection_id` | PK (`project_id`, `alias`); cascata dos dois lados. O perfil não muda |
| `favorite_objects` | `id`, `connection_id` (cascata), `database`, `object_id`, `kind`, `display_name`, `label`, `folder`, `sort_order` | Único por conexão, banco e objeto; até 1.000 por conexão |
| `script_bookmarks` | `id`, `project_id` (cascata), `relative_path`, `line`, `line_hash`, `label` | Até 200 por arquivo |
| `git_trusts` | `project_id` (cascata), `config_hash`, `approved_at_utc` | Só se a decisão 4 for "confiar por hash" |

- Projeto ativo e aba do painel ficam em `preferences` (`project.active`, `navigator.tab`); pasta do Git em `git.folder`.
- **Favorito pertence à conexão**, não ao projeto. O projeto mostra os das conexões ligadas a ele, e assim não há cópia. `database` é obrigatório na busca da sessão (`WorkspaceHost.FirstOf`, ADR-MDA-072).
- **Marcador:** `line_hash` é o SHA-256 da linha sem espaços nas pontas; o texto não é guardado. Ao abrir, se o hash não bate, procura a linha até 200 posições acima e abaixo; sem achar, mantém o número e mostra "posição aproximada". Com o arquivo aberto, a linha acompanha a edição por `TextAnchor`.
- Fechar ou esquecer um projeto apaga só o registro local. A pasta nunca é excluída pelo aplicativo.
- O banco cifrado (ADR-MDA-053) cobre essas tabelas sem mudança.

## 5. Arquitetura

### Reaproveitado

| Peça | Uso |
|---|---|
| `SessionWorkspaceViewModel`, `SqlEditorTabViewModel`, `SqlEditorHost`, `IEditorDocument` | Scripts com conexão; a página de texto usa o mesmo `SqlEditorHost` |
| `IScriptFileService`, `ScriptFileStore`, `ScriptFileCodec`, `AtomicFile` | Leitura e gravação, com codificação e quebra de linha preservadas |
| `EditorDraftUseCases` | Já guarda só o caminho da aba com arquivo: nada muda |
| `ConnectionTreeViewModel.EnsureSessionAsync`, `WorkspaceHost` | Abrir a sessão certa |
| `ISchemaModelSerializer`, `ModelViewModel` | Abrir `*.mdamodel.json` |
| `ISqlCredentialDetector`, `ISensitiveDataRedactor` | Aviso antes do commit; saída do Git em tela e log |
| `IConfirmationTokens` | Escopo = id local do projeto; hash = conteúdo confirmado |
| `OperationViewModel`, `OperationPanel`, `ConfirmationBox`, `NoticeBox`, `StatusLine`, `UserNotices`, `ButtonIcon`, `Pager`, `IPathPickerService` | Telas |
| `ExternalToolRunner` | A parte comum é extraída, ver abaixo |

Tarefas salvas (`saved_tasks`) e modelos de código (`sql_snippets`) continuam como estão: pertencem à conexão e ao usuário. A janela de tarefas ganha "Salvar no projeto", que grava o texto como arquivo.

### Projetos e portas

| Camada | Item |
|---|---|
| `Infrastructure/Processes` (biblioteca nova) | `BoundedProcess`: sem shell, `ArgumentList`, stdin, saída com limite, encerramento da árvore no cancelamento, busca do programa em pastas absolutas do `PATH` (`.exe` no Windows). Extraída do `ExternalToolRunner`, que passa a usá-la |
| `Infrastructure/Projects` (novo) | `ProjectFileStore`: árvore, caminhos contidos, criar, renomear, excluir, `mda-project.json` |
| `Infrastructure/Git` (novo, previsto na EAS e no DADS) | `GitClient`, `GitEnvironment`, `GitConfigGuard`, leitores de saída |
| `Application.Abstractions` | `Projects/IProjectFileStore`, `Git/IGitClient`, `Persistence/IProjectRepository`, `IFavoriteRepository`, `IScriptBookmarkRepository`; contratos em `Contracts/ProjectContracts.cs` e `GitContracts.cs` |
| `Application/Projects` | `ProjectUseCases`, `ProjectFileUseCases`, `FavoriteUseCases`, `ScriptBookmarkUseCases` |
| `Application/Git` | `GitRepositoryUseCases` (situação, diff, histórico, iniciar), `CloneRepositoryUseCase`, `GitCommitUseCase`, `GitSyncUseCase`, `GitBranchUseCase`, `GitConflictUseCase`, `PublicationScanner` |
| `Presentation.ViewModels/Projects` | `ProjectPanelViewModel`, `ProjectNodes`, `ProjectWindowViewModel`, `CloneViewModel`, `TextFileViewModel` |
| `Presentation.ViewModels/Git` | `GitViewModel` (parciais `Changes`, `History`, `Branches`, `Conflicts`), `DiffViewModel` |
| `Presentation.Controls` | `ProjectPanelView`, `GitView`, `DiffView`, `ProjectWindow`, `CloneWindow`, `TextFileView`, `Editor/BookmarkMargin.cs` |

Registro: `AddMdaProcesses()`, `AddMdaProjects()`, `AddMdaGit()` no Desktop. Nenhum pacote novo.

```csharp
public interface IGitClient
{
    Task<Result<GitInstallationDto>> DetectAsync(CancellationToken cancellationToken);
    Task<Result<GitRepositoryDto>> InspectAsync(string root, CancellationToken cancellationToken);
    Task<Result<GitStatusDto>> GetStatusAsync(string root, CancellationToken cancellationToken);
    Task<Result<GitDiffDto>> GetDiffAsync(string root, GitDiffRequest request, CancellationToken cancellationToken);
    // stage, unstage, discard, commit, log, branches, fetch, merge, push, clone, conflitos
}
```

`GitStatusDto` amplia o do DADS §17: branch, destacado, upstream, à frente, atrás, operação em andamento e `GitFileChangeDto` (caminho, caminho anterior, stage, trabalho, conflito). `InspectAsync` devolve `Ready`, `NotARepository`, `BlockedConfiguration` (com os nomes das chaves), `OwnedByOther` ou `UnsupportedVersion`. O caso de uso recebe o id do projeto; o caminho vem do repositório local, nunca da tela.

### Comandos

Chamados pelo caminho completo, com `-C <raiz>` e `--no-pager`. Saída sempre por `-z` ou formato próprio; nada é decidido por texto traduzido (`LC_ALL=C`).

| Operação | Comando |
|---|---|
| Configuração | `config --list --show-scope --includes -z` |
| Situação | `status --porcelain=v2 --branch -z --ignore-submodules=all --untracked-files=all` |
| Diff | `diff [--cached] --no-ext-diff --no-textconv --no-color --ignore-submodules=all -- <arquivo>` |
| Stage, tirar, descartar | `add --`, `restore --staged --`, `restore --` |
| Commit | `commit -F -` (mensagem pelo stdin); com `--no-verify` quando não houver hooks globais aceitos (decisão 5) |
| Histórico | `log -z --format=… --max-count=100 --skip=n` |
| Receber | `fetch --prune --no-recurse-submodules --progress`, depois `merge --ff-only` ou `merge --no-edit` |
| Enviar | `push --porcelain --progress --no-recurse-submodules <remoto> <branch>:<branch>` |
| Branch | `switch`, `switch -c`, `branch -d` (nunca `-D`) |
| Conflito | `checkout --ours/--theirs --`, `add --`, `merge --abort` |

Uma operação por repositório de cada vez. Leituras usam `GIT_OPTIONAL_LOCKS=0`, para não disputar o `index.lock` com outra ferramenta; o aplicativo nunca apaga esse arquivo.

## 6. Segurança

O detalhe está no ADR-087. O conteúdo da pasta é tratado como hostil mesmo quando o usuário a escolheu.

### Execução de programas pelo Git

Conferido em 27/12/2026 com o Git 2.56.1 no Windows, em repositórios de teste com programas-isca:

| Experimento | Resultado |
|---|---|
| `git status` comum em pasta com configuração maliciosa | Executou `core.fsmonitor`, um hook e o filtro `clean` |
| `git diff` comum | Executou também `diff.external` |
| Com `core.fsmonitor=false`, `core.hooksPath=/dev/null`, `--no-ext-diff` e `--no-textconv` | **O filtro `clean` ainda foi executado** em `status`, `diff` e `add`, e o `smudge` em `checkout` |
| `core.attributesFile` próprio para desligar filtros | Não funcionou: o `.gitattributes` do repositório prevalece |
| Hook definido em configuração (`hook.x.command`) com `core.hooksPath=/dev/null` | **Foi executado**; `--no-verify` o impediu no commit |
| `include.path` local | Aparece em `config --list --includes` como escopo local |
| Repositório bare plantado em subpasta | Executou o `fsmonitor`; `safe.bareRepository=explicit` recusou |
| `GIT_ALLOW_PROTOCOL=https:ssh` | Recusou `ext::`, `file://` e caminho local |

Conclusão: desligar opções conhecidas não basta. A defesa principal é uma **lista de permissão da configuração local**, com as opções desligadas como segunda camada.

1. **`GitConfigGuard`.** Antes de cada operação, lê a configuração e olha os escopos `local` e `worktree`. Só passam chaves sem execução nem desvio de rede: `core.*` de formato (`repositoryformatversion`, `bare=false`, `filemode`, `symlinks`, `ignorecase`, `autocrlf`, `eol` e afins), `core.hooksPath` (é anulada), `remote.*.url|fetch|pushurl|prune|tagopt|gh-resolved`, `branch.*`, `user.*`, `extensions.objectformat|refstorage|worktreeconfig`, `pull.*`, `push.default`, `commit.gpgsign` e `submodule.*.url|active`. Qualquer outra desliga o Git daquele projeto e mostra o nome da chave. Ficam de fora, por exemplo, `filter.*`, `diff.*`, `merge.*`, `hook.*`, `alias.*`, `credential.*`, `http.*`, `url.*`, `include*`, `core.sshCommand`, `core.fsmonitor`, `core.worktree`, `gpg.*` e `remote.*.uploadpack`.
2. **Configuração do usuário** (global e do sistema) é respeitada: são programas que ele instalou, como o GCM, o Git LFS e a assinatura.
3. **Ambiente.** Todas as variáveis `GIT_*` herdadas são removidas. Entram `GIT_TERMINAL_PROMPT=0`, `GIT_ALLOW_PROTOCOL=https:ssh`, `GIT_LITERAL_PATHSPECS=1`, `GIT_NO_LAZY_FETCH=1` nas leituras, `GIT_EDITOR=:`, `GIT_CEILING_DIRECTORIES` com a pasta-mãe e `LC_ALL=C`.
4. **Opções fixas:** `core.fsmonitor=false`, `core.hooksPath` (vazio, ver decisão 5), `safe.bareRepository=explicit`, `submodule.recurse=false`, `core.protectNTFS=true`, `core.protectHFS=true`, `maintenance.auto=false`.
5. **`safe.directory`** nunca é alterado nem contornado. `GIT_DIR` nunca é definido, porque isso pula a checagem de dono da pasta.
6. **Raiz:** o `.git` precisa estar na raiz do projeto e `rev-parse --show-toplevel` precisa devolvê-la. Projeto em subpasta de um repositório maior funciona sem Git na v1.
7. **SSH:** `BatchMode=yes` quando o usuário não tem comando próprio, para não travar à espera de resposta. A identidade do servidor nunca é aceita automaticamente.

### Endereço, clone e argumentos

- Aceitos: `https://`, `ssh://` e `usuario@servidor:caminho`. Recusados: `http://`, `git://`, `file://`, `ext::`, caminho local, servidor iniciado por `-`, caracteres de controle e `https://` com usuário ou senha embutidos.
- `clone --no-checkout --no-recurse-submodules --template= --config core.symlinks=false` para uma pasta temporária ao lado do destino. Depois `ls-tree -r -l -z` confere a árvore, o usuário vê o resumo, os arquivos são gravados e a pasta é renomeada. `GIT_LFS_SKIP_SMUDGE=1` evita baixar arquivos LFS sem pedido.
- Limites: aviso acima de 5.000 arquivos ou 200 MiB, recusa acima de 50.000 arquivos ou 2 GiB; a pasta temporária é medida durante a transferência e o processo é encerrado ao passar do limite. Cancelar ou falhar apaga só a pasta temporária criada, sem seguir links.
- Nome de branch passa por `check-ref-format --branch`, não começa com `-` e vai depois de `--end-of-options`. Caminhos vão sempre depois de `--`.

### Arquivos do projeto

- `ProjectFileStore.Resolve` é o único caminho para um arquivo: recusa absoluto, `..`, `:` (fluxos do NTFS), nomes reservados do Windows, ponto ou espaço no fim, caracteres de controle, qualquer componente `.git` (em qualquer caixa e na forma curta `GIT~1`), e confere que o resultado continua sob a raiz.
- Links simbólicos e junções não são seguidos: aparecem na árvore como "link, não aberto". A checagem é repetida em cada componente antes de ler ou gravar.
- Limites: 10.000 entradas, 20 níveis, 64 MiB por arquivo aberto. O editor já trata documentos grandes e linhas longas.
- Nomes são mostrados com caracteres de controle e de direção de texto substituídos, para não disfarçar a extensão.
- O aplicativo só abre `.sql`, `.txt`, `.md`, `.json` e `*.mdamodel.json`. Nunca chama o programa padrão do sistema.
- Um script clonado passa pelo fluxo normal: abrir não executa, `ExecuteQueryUseCase` avalia o risco e o somente leitura vale. A ligação entre apelido e conexão é sempre feita pelo usuário, e o ambiente vem do perfil local, nunca do arquivo.

### Publicação

`PublicationScanner` roda **antes do commit** (conteúdo no stage) e **antes do envio** (linhas incluídas em todos os commits que o remoto não tem, inclusive os feitos em outra ferramenta).

| Nível | Critério | Efeito |
|---|---|---|
| Segredo provável | Chave privada, token de formato conhecido, `://usuario:senha@`, `PASSWORD '…'`, `IDENTIFIED BY '…'`, `pwd=` em texto de conexão | Confirmação própria, com arquivo e linha, sem mostrar o valor |
| Possível credencial | `ISqlCredentialDetector` em `.sql` | Aviso na confirmação (o detector é amplo: uma coluna `password` já o aciona) |
| Possíveis dados | 100 ou mais linhas em `INSERT`, arquivo de dados ou de banco, arquivo acima de 5 MiB | Aviso na confirmação |
| Não verificado | Binário ou com linha acima de 16 Mi caracteres | Dito com clareza, nunca como "limpo" |

- Enviar confirma sempre: remoto, branch, commits e achados. O token fica ligado ao SHA-256 do remoto, do branch, do commit e dos achados; se algo mudar, pede de novo.
- A verificação reduz enganos e não garante ausência de segredos; a tela diz isso.
- O aplicativo nunca pede, guarda nem recebe credencial do Git. Endereço de remoto com senha embutida é mascarado e gera aviso.
- Log: só subcomando, código de saída e duração. Sem caminhos, mensagem de commit ou endereço. O erro do Git vai para a tela pelo `ISensitiveDataRedactor`, limitado a 2.000 caracteres.
- Sem evento de auditoria: a auditoria (ADR-MDA-016) trata operações no banco, e o histórico do Git já registra commits.
- `AiRuleTests` passa a proibir que o código de IA use projetos e Git.

## 7. Sprints

Antes de cada PR que grava ou chama processo: `/security-review`. Cada sprint começa pela busca do que já existe.

| Sprint | Entrega | Pronto quando |
|---|---|---|
| 88 | **Base.** `ProjectFileStore`, formato do arquivo, migration `AddProjects`, `ProjectUseCases`, extração do `BoundedProcess` | Testes de caminhos hostis passam em Windows e Linux; os testes de backup continuam passando |
| 89 | **Painel Projeto e scripts.** Abas do painel, menu Projeto, `ProjectWindow`, árvore, ações de arquivo, vínculo com conexão, página de texto, aviso de arquivo alterado fora | Criar, abrir, editar sem conexão, executar com conexão e fechar, só com teclado |
| 90 | **Favoritos e marcadores.** Tabelas e casos de uso, menus, margem do editor, reposicionamento, listas | Favorito abre o objeto no banco certo; marcador acompanha a edição e resiste a mudança externa |
| 91 | **Git, leitura.** PoC-08, `GitClient`, `GitConfigGuard`, detecção, situação, diff, histórico, página Git | Nenhum programa-isca é executado; situação e diff corretos com nomes acentuados, espaços e renomeação |
| 92 | **Git, gravação local.** Iniciar, stage, descartar, commit, `PublicationScanner`, restaurar versão | Segredo plantado é apontado; o commit contém só o que foi mostrado |
| 93 | **Remoto e branches.** Clone, buscar, receber, enviar, branches | Ida e volta entre dois clones; cancelar um clone não deixa sobras |
| 94 | **Conflitos.** Mesclar, resolver, concluir, desfazer; estados de rebase e cherry-pick feitos fora mostrados sem ações | Conflito de conteúdo, de exclusão e no `mda-project.json` resolvidos na tela |
| 95 | **Encerramento.** Conferência das telas, traduções, documentação, `CLAUDE.md`, `Fase-12-aceite.md` | Suíte completa nos dois sistemas; roteiro de aceite escrito |

As Sprints 88 a 90 entregam valor sozinhas e não dependem do Git. A 91 depende da 88; a 92, da 91; a 93, da 92; a 94, da 93.

### Tarefas e arquivos

**88.** Criar `src/Infrastructure/{Processes,Projects}`, contratos, portas e `src/Application/Projects`. Alterar `ExternalToolRunner.cs`, `MdaDbContext.cs`, `Records/`, `Repositories/`, `DesktopHost.cs`, a solution, `ProductionAssemblies.cs` e `LayerDependencyTests.cs`. Testes: `Unit.Application` e um novo `Integration.Projects`.

**89.** Alterar `MainWindow.axaml`, `ShellViewModel.cs`, `ShortcutRegistry.cs`, `Icons.axaml`, `Strings*.resx`, `Strings.cs`. Em `SessionWorkspaceViewModel.cs`, separar de `OpenFileAsync` um `OpenPathAsync(caminho)`, usado pelo seletor e pelo projeto. `ScriptFileContent` ganha data e tamanho do arquivo, e `SaveTabAsync` passa a perguntar antes de sobrescrever mudança externa (vale para todo arquivo `.sql`). `ScriptFileStore.ReadAsync` ganha limite de tamanho. PoC: `SqlEditorHost` numa página sem sessão, com autocomplete só de palavras-chave.

**90.** Alterar `ConnectionTreeView.Menus.cs`, `SqlEditorHost.cs` (margem), `IEditorDocument.cs` (âncora de linha) e `AvaloniaEditDocument.cs`. PoC: margem com leitor de tela; se não for anunciada, a lista de marcadores é o caminho acessível.

**91.** Criar `src/Infrastructure/Git`, `src/Application/Git`, `GitViewModel` e `DiffView`. Preferências: pasta do Git. PoC-08: versão mínima (Ubuntu 22.04 traz a 2.34 e o Debian 12 a 2.39, a confirmar), `--end-of-options` e `safe.bareRepository` nas versões antigas. Limites do diff: 2 MiB e 20.000 linhas, com aviso de corte.

**92 a 94.** Casos de uso e telas da seção 5. Trocar de branch, receber, mesclar, descartar e restaurar são recusados enquanto houver aba do projeto com alterações; depois, as abas sem alterações são recarregadas. `ConfirmationRuleTests` ganha `GitCommitUseCase`, `GitSyncUseCase` e `CloneRepositoryUseCase`, em um caso próprio, pois a regra atual trata de banco.

## 8. Testes

| Tipo | O que cobre |
|---|---|
| Unitários | Leitura de `status`, `log` e `diff` (saídas gravadas, inclusive truncadas); `GitConfigGuard` por chave; endereços; `PublicationScanner` com falsos positivos conhecidos; reposicionamento de marcador; JSON do projeto (ida e volta, limites, versão futura) |
| Integração, arquivos | Links simbólicos e junções, `..`, `.GIT`, `GIT~1`, `con.sql`, `a.sql:x`, nomes com direção de texto invertida, pasta de dados dentro do projeto |
| Integração, Git real | **Repositório-armadilha:** programas-isca em hooks, `hook.*`, `fsmonitor`, `filter`, `diff`, `merge`, `include`, `sshCommand`, `credential.helper`, submódulo e bare plantado. Todas as operações públicas rodam e nenhuma isca pode deixar marca |
| Integração, remoto | Repositório bare local, com o protocolo `file` liberado só por opção interna do teste; sem rede. HTTPS e SSH reais ficam no aceite manual |
| Contra vazamento | Projeto criado com perfil de servidor, usuário e senha conhecidos: nenhum arquivo da pasta nem do log contém esses textos |
| Arquitetura | `Process` só em `Processes` e nos lugares atuais; IA sem acesso a projetos e Git; camadas |
| Interface | Smoke de cada fluxo, menus com ícone e registro, chaves nos dois idiomas, nomes acessíveis |

O CI usa o Git dos runners. Sem Git, os testes locais são pulados com motivo; no CI, falham.

## 9. Riscos e aceite manual

| Risco | Resposta |
|---|---|
| Versão nova do Git cria outra chave que executa programas | A lista é de permissão: chave desconhecida bloqueia. O teste da armadilha roda no Git atual do CI |
| Bloqueio frequente em repositórios legítimos (LFS local, `core.sshCommand` por repositório) | Decisão 4; medir no aceite com repositórios reais |
| Git LFS envia os objetos por um hook `pre-push` do repositório, que não é executado: o remoto ficaria com ponteiros sem conteúdo | Enviar é recusado quando o `.gitattributes` usa `filter=lfs`, com a orientação de usar o terminal; commit e leitura funcionam |
| Muitos avisos de credencial ensinam a clicar sem ler | Dois níveis; só o provável pede confirmação própria |
| Autenticação trava ou abre janela escondida | Sem terminal, `BatchMode`, Cancelar sempre disponível; aceite com GCM e agente SSH |
| Projeto em pasta sincronizada (OneDrive, Dropbox) corrompe o `.git` | Aviso ao criar; pasta padrão fora de Documentos (decisão 3) |
| `MainWindow`, `ShellViewModel` e o editor são áreas muito alteradas | Sprints 89 e 90 em PRs pequenos |

Roteiro para `Fase-12-aceite.md`: GitHub, GitLab e Bitbucket por HTTPS com GCM e por SSH com agente; sem Git instalado; Git antigo no Linux; pasta de outro usuário; repositório grande e cancelamento; commit assinado; LFS; edição do mesmo arquivo em outra ferramenta; conflito real entre duas pessoas; segredo plantado; NVDA e Orca na árvore, no diff e nos marcadores; temas, escalas, inglês; X11 e Wayland.

## 10. Decisões do responsável pelo produto

| # | Decisão | Opções | Recomendação |
|---|---|---|---|
| 1 | Aprovar a EFT 1.4 com RF-MDA-008, 017 e 027 e CA-MDA-016 e 017 | (a) aprovar; (b) seguir só com os textos dos módulos | **(a)**: marcadores não têm base em nenhum documento |
| 2 | Ordem em relação à Fase 9 | (a) Fase 12 antes; (b) Fase 9 antes; (c) só as Sprints 88 a 90 antes | **(a)**: a versão candidata e a revisão de segurança cobrem o Git uma só vez. Custo: o lançamento atrasa oito sprints |
| 3 | Pasta padrão dos projetos | (a) `<pasta pessoal>/MyDataAdministrator/Projetos`; (b) Documentos | **(a)**: no Windows, Documentos costuma ser sincronizado com o OneDrive |
| 4 | Repositório com configuração bloqueada | (a) Git sempre desligado; (b) o usuário vê as chaves e os comandos e confia; a confiança vale até a configuração mudar (hash); `hook.*` nunca é aceito | **(b)**: `core.sshCommand` por repositório é comum e, sem isso, o usuário fica sem saída |
| 5 | Hooks | (a) nenhum; (b) só os da pasta global do usuário, com caminho absoluto fora do projeto; (c) também os do repositório | **(b)**: mantém verificadores de segredo corporativos e nunca executa os do projeto |
| 6 | Segredo provável no commit ou envio | (a) avisar e permitir com confirmação própria; (b) bloquear | **(a)**: o detector erra, e o terminal contornaria o bloqueio |
| 7 | Favoritos no repositório | (a) só locais na v1; (b) versionados com o projeto | **(a)**: dependem da conexão de cada um e publicariam nomes de objetos |
