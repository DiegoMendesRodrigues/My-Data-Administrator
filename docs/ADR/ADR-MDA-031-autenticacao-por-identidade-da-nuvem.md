# ADR-MDA-031 — Autenticação por identidade da nuvem

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-003, RNF-MDA-003, RNF-MDA-004, RNF-MDA-012, EFT §10.1; complementa o ADR-MDA-028 |

## Contexto

Aurora, Cloud SQL, AlloyDB e Azure SQL aceitam um token de curta duração no lugar da senha (IAM do banco, Microsoft Entra ID). O token nasce das credenciais que o usuário já tem na máquina (AWS CLI e SSO, Azure CLI, gcloud). O aplicativo não deve guardar chave de nuvem nem escrever token em disco ou em log.

## Decisão

1. **Porta `IAccessTokenProvider`** (`Application.Abstractions`): `Kind` (`aws-iam`, `azure-entra`, `google-iam`) e `AcquireAsync(AccessTokenRequest)`, que devolve um `SecretLease`. Um adaptador por provedor, em projetos próprios: `Infrastructure/Cloud.Aws`, `Cloud.Azure`, `Cloud.Google`. Os SDKs de nuvem só aparecem nesses projetos (teste de arquitetura).
2. **`ICredentialSource`** (implementado em `Engines/Connectivity`, usado por `SessionManager` e `TestConnectionUseCase`) decide a credencial do perfil: a senha do cofre (`UsernamePassword`) ou o token do provedor do conector (`ExternalIdentity`). O mapa conector → provedor, serviço e porta é fixo no código; `ExternalIdentity` em conector fora do mapa é `connection.identity_unsupported`.
3. **Origem das credenciais: só a cadeia padrão do SDK.** AWS: perfil nomeado (opção `aws_profile`), SSO, variáveis de ambiente ou papel da instância; Azure: `DefaultAzureCredential` (CLI, Visual Studio, navegador; opção `tenant`); Google: Application Default Credentials. Sem credencial na cadeia o erro é `Dependency`, com mensagem fixa e acionável (nunca o texto do SDK, que pode citar arquivos e perfis).
4. **O token vive só na `SecretLease`** da abertura da conexão: PostgreSQL e MySQL recebem-no como senha; o SQL Server recebe-o em `SqlConnection.AccessToken` (`ConnectionOptions.UsesAccessToken`). Cache do MSAL e do SDK ficam em memória; nada vai para o SQLite, o cofre ou o log.
5. **Desvio do plano: sem ganchos periódicos de senha.** O plano previa `UsePeriodicPasswordProvider`, `ProvidePasswordCallback` e `AccessTokenCallback`. A sessão do aplicativo é uma conexão aberta de uma vez, e cada abertura pede um token novo, então o token nunca vence no meio de uma operação; os ganchos só servem a pools de conexões, que o aplicativo não usa (`Pooling=false`).
6. **TLS obrigatório.** Perfil com `ExternalIdentity` exige "Exigir TLS" (`connection.identity_requires_tls`), pois o token é uma credencial.
7. **Aurora DSQL** (`aurora-dsql`) só aceita IAM: o usuário `admin` usa o token de administrador, os demais o token comum.
8. **Pacotes novos:** `AWSSDK.RDS` e `AWSSDK.DSQL` (Apache 2.0, com `AWSSDK.Core`), `Azure.Identity` (MIT) e `Google.Apis.Auth` (Apache 2.0); versões em `Directory.Packages.props`.

## Consequências

- O teste real contra as nuvens depende de contas do responsável; o CI cobre o mapa, a escolha do provedor, as opções e os erros com um provedor falso.
- Cloud SQL e AlloyDB com IAM costumam exigir o Cloud SQL Auth Proxy ou IP privado (fora do escopo, plano da Fase 6); o conector só entrega o token.

## Complemento (30/12/2026, revisão geral)

- **O token do Entra ID e o do Google só vão para os domínios oficiais dos serviços** (`CredentialSource.IsServiceHost`; lista em `docs/connectors/`). Esses tokens não são ligados a um servidor: quem os recebe pode usá-los, e o TLS só garante que o servidor é dono do nome digitado. IP e nome próprio (inclusive o SAN personalizado do Cloud SQL) são recusados com `connection.identity_host_refused`, antes de pedir o token.
- O token da AWS fica livre: é assinado para um servidor, porta e usuário, e não vale em outro.
