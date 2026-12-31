# ADR-MDA-105 — Contas no GitHub

| Campo | Valor |
|---|---|
| Status | Aprovado (27/12/2026) |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-066 a 069 e CA-MDA-018 e 019 (propostos para a EFT 1.5); RNF-MDA-004 |
| Substitui | Altera o ADR-MDA-086 (que deixava as APIs de hospedagem fora do escopo) |

## Contexto

O responsável pelo produto quer conectar o aplicativo ao GitHub sem indicar um repositório, escolher o repositório depois e criar e gerenciar repositórios. Isso só é possível pela API REST do serviço, que exige uma credencial guardada pelo aplicativo. O ADR-MDA-086 excluiu as APIs e decidiu que o aplicativo nunca pede nem guarda credencial.

## Opções consideradas

1. **Token pessoal (PAT) colado pelo usuário.** O usuário cria e revoga o token no site.
2. **OAuth por código de dispositivo.** Mais confortável, mas exige registrar um aplicativo OAuth no GitHub. Fica como evolução.
3. **Programa `gh`.** Mais uma dependência externa, com versões e formatos próprios.

Para o transporte (clonar, buscar, enviar): **credenciais do usuário**, como hoje (Git Credential Manager ou SSH), ou **o token do aplicativo** entregue ao Git por cabeçalho HTTP em variável de ambiente. A segunda põe o token em todo processo do Git, com risco de ele seguir para outro endereço.

## Decisão

- PAT. Só o GitHub.com (`api.github.com`, endereço fixo), sem pacote novo (`HttpClient` e `System.Text.Json`).
- O token fica no cofre do sistema (ADR-MDA-003). A tabela `git_host_accounts` guarda login e a chave do cofre, nunca o token.
- O token serve **somente à API**. O Git continua com as credenciais do usuário: as regras do ADR-MDA-086 e 087 sobre ele não mudam.
- O endereço da API é fixo. Sem redirecionamento, sem ignorar o TLS, resposta e paginação limitadas.
- Endereço de clone devolvido pela API passa pela validação atual e tem de ser de `github.com`.
- Primeira entrega: conectar conta, listar e buscar repositórios, clonar ou ligar a um projeto, criar (privado por padrão), renomear, descrição, branch padrão, visibilidade, arquivar e excluir.
- Toda ação que altera o serviço pede confirmação ligada ao conteúdo; excluir pede o nome digitado, exceção ao diálogo único do ADR-MDA-015. Nada é repetido automaticamente.
- Auditoria `githost.*`, sem nome de repositório.
- A IA não acessa contas nem tokens.

Fora do escopo: outros serviços de hospedagem, incluído o GitLab, e o GitHub Enterprise Server. Fora da primeira entrega: colaboradores e permissões, pull requests, issues, webhooks, proteção de branch e transferência de dono.

## Consequências

- O aplicativo passa a guardar uma credencial de grande alcance, conforme os escopos do token.
- Quem usa o aplicativo sem Git Credential Manager nem SSH lista e administra repositórios, mas precisa configurar um deles para clonar e enviar.
- Os prefixos de token (`ghp_`, `github_pat_`, `gho_`) entram no `SensitiveDataRedactor` e no `PublicationScanner`.

## Validação

PoC com conta real no GitHub antes de implementar: escopos mínimos, paginação e Git Credential Manager no Windows e no Linux. Testes dos clientes com respostas falsas (paginação, 401, 403, 404, 429, redirecionamento, endereço de clone de outro servidor) e teste opcional contra conta descartável.

## Complemento de 31/12/2026: aviso de versão nova

O aviso de atualização (ADR-MDA-007, opção E1) consulta a última release deste projeto. O cliente (`ReleaseFeedClient`) também fica em `Infrastructure/GitHosting`, mantendo este o único projeto que fala com `api.github.com`. Ele é anônimo: nunca envia o token, não segue redirecionamento, lê só o nome da tag, e a página aberta é uma constante do aplicativo. A consulta automática vem desligada.
