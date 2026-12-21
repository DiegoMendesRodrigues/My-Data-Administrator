# ADR-MDA-028 — Opções do conector e autenticação por identidade externa

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21; a parte de tokens entra na Sprint 36) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003, RF-MDA-007, RNF-MDA-003, RNF-MDA-004, CA-MDA-001, CA-MDA-010, EFT §2.3 e §10.1 |

## Contexto

Os serviços gerenciados (Aurora, Cloud SQL, AlloyDB, Azure SQL...) precisam de dados que não cabem no perfil atual: região, nome do perfil da nuvem, tenant. `ConnectionOptions.ProviderOptions` existia, mas `FromProfile` passava um dicionário vazio e o perfil não gravava nada. `AuthenticationKind` já tem `Token` e `ExternalIdentity`, sem uso.

## Decisão (Sprint 34: opções do conector)

1. **`ConnectionProfile.ProviderOptions`**: dicionário de texto, gravado em `connection_profiles.provider_options` (JSON, migration `AddProviderOptions`) e entregue ao conector em `ConnectionOptions.ProviderOptions`. A edição de um perfil substitui o conjunto inteiro; duplicar copia as opções.
2. **Nunca segredo.** O domínio recusa chave com cara de segredo (`password`, `secret`, `token`, `credential`, `apikey`, `accesskey`, `privatekey`, `sas`...; `connection.option_sensitive`), nome inválido, mais de 20 opções ou valor com mais de 256 caracteres. A senha continua só no `ISecretStore`.
3. **O conector declara as chaves.** `ConnectorDescriptor.ProviderOptionKeys` lista as chaves aceitas; criar e editar recusam qualquer outra (`connection.option_unknown`). Conector sem opções não aceita nenhuma.
4. **Sem interface genérica ainda.** O editor só ganha campos de opções quando um conector declara chaves (Sprint 35 em diante).

## Decisão (Sprint 36: identidade externa, a detalhar quando a sprint começar)

Porta `IAccessTokenProvider` com um adaptador por provedor (`Infrastructure/Cloud.Aws`, `Cloud.Azure`, `Cloud.Google`); credenciais só pela cadeia padrão do SDK; token gerado ao abrir a conexão e mantido só em memória (`SecretLease`), injetado pelos ganchos dos drivers (`UsePeriodicPasswordProvider`, `ProvidePasswordCallback`, `AccessTokenCallback`); chave estática, se houver, vai para o `ISecretStore`; cache do MSAL só em memória.

## Consequências

- O perfil guarda valores não sensíveis em JSON; uma migration nova.
- Todo conector com opções precisa declarar as chaves e documentá-las em `docs/connectors/`.
