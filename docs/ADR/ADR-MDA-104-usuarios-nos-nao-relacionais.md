# ADR-MDA-104 — Usuários e permissões nos bancos não relacionais

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 14); implementado (Fase 14), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-004, CA-MDA-009; estende o ADR-069 |
| Substitui | — |

## Contexto

A gestão de usuários não existe em nenhum conector não relacional. Parte deles administra usuários pela própria conexão; outros, só pelo IAM ou pelo painel do provedor.

## Opções consideradas

1. **Estender `IAccessControlProvider`** onde a administração passa pela conexão atual.
2. Integrar as APIs de controle das nuvens: novas credenciais, SDKs e outra fronteira de segurança.
3. Comandos livres no editor: contraria o ADR-096.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1.

| Banco | Pela conexão | Proposta |
|---|---|---|
| MongoDB | `createUser`, `updateUser`, `dropUser`, papéis, `usersInfo` | Suportado; Atlas `Unsupported` |
| FerretDB | comandos parciais no 2.x (não verificado) | Parcial, conforme o teste |
| Redis/Valkey | `ACL SETUSER/DELUSER/GETUSER/LIST`; persistir pede `ACL SAVE` ou `CONFIG REWRITE`, com aviso | Suportado; ElastiCache, Azure Cache e Memorystore `Unsupported` |
| CouchDB | `_users`, `_security`, administradores do nó | Suportado |
| Couchbase | REST `/settings/rbac/users` | Suportado; Capella `Unsupported` |
| Cassandra | `ROLE`, `GRANT`, `REVOKE` (exige `PasswordAuthenticator`) | Suportado; Keyspaces `Unsupported` |
| DynamoDB | só IAM | `Unsupported` |
| Cosmos DB | RBAC por ARM e Entra | `Unsupported` |

- Senha só no cofre ou na memória, mascarada na prévia, fora de log e auditoria; confirmação sempre; somente leitura bloqueia no caso de uso e no conector.
- A administração usa portas tipadas; `CqlGuard` e `SingleReadGuard` seguem valendo no editor.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

A regra que limita quem escreve no Redis (`RedisWriteRuleTests`) inclui a classe de usuários.

## Validação

Integração em MongoDB, Redis, Valkey, CouchDB, Couchbase, Cassandra (container com autenticação ligada) e FerretDB.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Não integrar IAM nem APIs de controle das nuvens nesta fase: recomendação **sim**.
