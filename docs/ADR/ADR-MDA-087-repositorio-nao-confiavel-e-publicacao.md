# ADR-MDA-087 — Repositório não confiável e proteção na publicação

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026) |
| Data | 2026-12-27 |
| Requisitos | RNF-MDA-003, 004 e 010; CA-MDA-010; EAS §16; propostos: CA-MDA-016 e 017 |
| Substitui | — |

## Contexto

Há dois riscos opostos. **Entrada:** uma pasta recebida (clone, ZIP, rede, pendrive) pode ter links, nomes e configuração do Git feitos para ler, gravar ou executar fora do esperado. O clone não traz `.git/config` nem hooks da origem, mas uma pasta copiada traz. **Saída:** um commit enviado expõe senhas, dados e nomes de servidores, e apagar depois não garante a remoção.

Experimentos com o Git 2.56.1 no Windows (27/12/2026), com programas-isca:

- `git status`, sem nenhuma ação do usuário, executou `core.fsmonitor`, um hook e `filter.*.clean`.
- Com `fsmonitor`, hooks, diff externo e textconv desligados, o filtro continuou sendo executado em `status`, `diff`, `add` e `checkout`.
- Apontar `core.attributesFile` para um arquivo próprio não desligou o filtro.
- Um hook definido por `hook.<nome>.command` foi executado apesar de `core.hooksPath=/dev/null`.
- Um bare plantado em subpasta executou o `fsmonitor`; `safe.bareRepository=explicit` o recusou.
- `GIT_ALLOW_PROTOCOL=https:ssh` recusou `ext::`, `file://` e caminho local.

## Opções consideradas

1. **Desligar as opções perigosas conhecidas.** Os testes mostram que falha, e cada versão do Git pode criar outra.
2. **Ignorar a configuração local.** O Git não oferece isso, e remotos e branches ficam nela.
3. **Lista de permissão da configuração local**, com as opções desligadas como segunda camada.
4. **Isolar o Git em contêiner ou sandbox.** Não há solução comum a Windows e Linux, e quebraria as credenciais.

## Decisão

Opção 3.

**Entrada**

- Antes de cada operação, `GitConfigGuard` lê `git config --list --show-scope --includes -z`. Chave dos escopos `local` ou `worktree` fora da lista de permissão desliga o Git daquele projeto, com o nome da chave na tela.
- O usuário pode confiar na configuração vendo as chaves e os comandos. A confiança fica presa ao SHA-256 das entradas bloqueadas e cai quando elas mudam. As chaves `hook.*` nunca podem ser aceitas. *(decisão 4 do plano)*
- As configurações global e do sistema são respeitadas: pertencem ao usuário.
- Hooks do projeto nunca são executados: `core.hooksPath` é sempre substituído e o commit usa `--no-verify` quando não há hooks globais. Só valem os hooks de pasta global do usuário, em caminho absoluto fora do projeto. *(decisão 5 do plano)*
- Ambiente limpo de `GIT_*`; protocolos só `https` e `ssh`; sem terminal; `safe.bareRepository=explicit`; submódulos ignorados. `safe.directory` nunca é alterado e `GIT_DIR` nunca é definido.
- Clone sem gravar arquivos, com links simbólicos desligados, em pasta temporária; a árvore é conferida antes de gravar, com limites de quantidade e tamanho.
- Arquivos só por `IProjectFileStore`: caminho contido na raiz, sem seguir links ou junções, sem `.git`, sem nomes especiais, com limites. Nada é aberto pelo programa padrão.
- Abrir um script nunca o executa. O vínculo com a conexão é local e feito pelo usuário.

**Saída**

- `PublicationScanner` verifica o stage antes do commit e as linhas de todos os commits ainda não enviados antes do envio. Segredo provável pede confirmação própria; possível credencial e possíveis dados aparecem como aviso; o que não foi lido é dito.
- Enviar confirma sempre, com token ligado ao remoto, ao branch, ao commit e aos achados.
- `.gitignore` inicial com arquivos de banco, dados e chaves.
- Endereço com senha embutida é recusado no clone e mascarado se já existir. Logs sem caminho, endereço, mensagem ou saída do Git.

## Consequências

- Repositórios legítimos com `core.sshCommand`, filtro ou helper locais pedem a confiança do usuário.
- Quem depende de hooks do repositório (husky, por exemplo) precisa do terminal; a tela avisa.
- O Git LFS envia os objetos por um hook do repositório. Como ele não roda, o envio de repositório com `filter=lfs` é recusado, para não publicar ponteiros sem conteúdo.
- A verificação de segredos tem falsos positivos e falsos negativos. É prevenção de engano, como o Security Engine, e não garantia.
- Fora do alcance: outro programa do mesmo usuário alterando a pasta entre a conferência e o uso, e falhas do próprio Git. A versão instalada é mostrada.
- Link simbólico em repositório clonado no Linux vira arquivo de texto com o destino.

## Validação

Teste do repositório-armadilha: programas-isca em todas as chaves conhecidas que executam comandos, em hooks, submódulo e bare plantado; todas as operações públicas do cliente rodam e nenhuma isca pode ser executada, no Windows e no Linux, com o Git do CI. Testes de caminhos hostis nos dois sistemas. Segredos plantados no stage e em commit intermediário não enviado. Revisão de segurança antes de cada PR das Sprints 88 e 91 a 94.

## Complemento (27/12/2026, revisão de segurança)

- Um `.git` abaixo da raiz (ou, no Windows, uma pasta vinculada) desliga o Git do projeto, sem opção de confiar: o Git obedeceria à configuração de um repositório que não é conferida. Projetos com submódulos inicializados são recusados.
- O envio usa o endereço que o próprio Git resolve (`remote get-url --push --all`): tem de ser um só, https ou SSH, sem senha, e é ele que a confirmação mostra e liga ao token. Quando difere do endereço de busca, a verificação lê todo o histórico do branch.

## Complemento (30/12/2026, revisão geral)

- `.git/commondir`, `objects/info/alternates` com caminho de rede (direto ou por outra pasta) e link de `.git` para a rede desligam o Git do projeto, sem opção de confiar, antes do primeiro comando: no Windows, o Git entraria no servidor de outra pessoa com a conta do usuário. `alternates` para pasta local (`git clone --shared`) continua aceito.
- A verificação antes do envio também lê as mensagens dos commits.
- A diferença é lida em fluxo, até o fim, qualquer que seja o tamanho (antes, só os primeiros 50 MiB). Só fica como não verificado o arquivo binário ou a linha com mais de 16 Mi caracteres. O resumo que liga a confirmação cobre a diferença inteira.
