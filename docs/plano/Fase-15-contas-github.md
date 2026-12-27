# Fase 15 — Contas no GitHub

**Estado:** aprovada em 27/12/2026 e **encerrada no código**, antes das Fases 13 e 14. A PoC com conta real não foi feita: está no [aceite manual](Fase-15-aceite.md), pendente. Decisão de arquitetura no [ADR-MDA-105](../ADR/ADR-MDA-105-contas-em-servicos-git.md).

## Pedido

Conectar ao GitHub sem definir o repositório, escolher o repositório depois, e criar e gerenciar repositórios. O GitLab saiu do planejamento por decisão do responsável pelo produto (27/12/2026).

## Como fica para o usuário

1. **Conta:** informa um token do GitHub. O aplicativo valida e mostra o login.
2. **Repositórios:** lista os seus e os das organizações, com busca. Escolhe um para clonar ou ligar ao projeto aberto, ou cria um novo (privado por padrão).
3. **Gerenciar:** renomear, descrição, branch padrão, visibilidade, arquivar e excluir, sempre com confirmação.

## Decisões

| # | Decisão | Recomendação |
|---|---|---|
| D1 | Token pessoal ou login pelo navegador | Token na primeira entrega |
| D2 | O Git usa as credenciais do usuário ou o token do aplicativo | As do usuário |
| D3 | Excluir repositório já na primeira entrega | Sim, digitando o nome |
| D4 | GitHub Enterprise Server | Fora, pois não será testado |
| D5 | Visibilidade padrão ao criar | Privado |
| D6 | Colaboradores e pull requests | Depois |
| D7 | Auditar ações remotas | Sim, sem nomes |
| D8 | Quando entra | Agora, antes das Fases 13 e 14 (os números de sprint se mantêm) |

## Sprints

| Sprint | Entrega |
|---|---|
| 126 | Aprovação do ADR, EFT 1.5 e PoC com conta real no GitHub |
| 127 | Contas: tabela, cofre, validação do token, tela, proteção nos logs |
| 128 | Listar e escolher; clonar ou ligar a um projeto |
| 129 | Criar repositório e publicar o projeto atual |
| 130 | Renomear, descrição, branch padrão, visibilidade, arquivar e excluir |
| 131 | Aceite, revisão de segurança e documentação |

## Arquitetura

Projeto novo `Infrastructure/GitHosting` (`GitHubApiClient`); portas e contratos em `Application.Abstractions`; casos de uso em `Application/GitHosting`; migration `AddGitHostAccounts`; telas em `Presentation`. Testes de arquitetura passam a cobrir o projeto e impedem que a IA o use.

## Requisitos propostos para a EFT 1.5

- **RF-MDA-066:** conectar uma conta do GitHub sem indicar repositório, com a credencial no cofre do sistema.
- **RF-MDA-067:** listar e escolher um repositório da conta para clonar ou ligar a um projeto.
- **RF-MDA-068:** criar repositório.
- **RF-MDA-069:** gerenciar repositório (renomear, descrição, branch padrão, visibilidade, arquivar, excluir) com confirmação.
- **CA-MDA-018:** o token não aparece em log, erro, argumento de processo nem banco local.
- **CA-MDA-019:** tornar público e excluir exigem confirmação explícita, e nada é repetido automaticamente.
