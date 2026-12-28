# ADR-MDA-088 — Túnel SSH e proxy SOCKS na conexão

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 13); implementado nas Sprints 98 a 100 (28/12/2026), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-003 e 007, RNF-MDA-003 e 014, CA-MDA-001 e 010; EFT §5.1 e §23.2 |
| Substitui | — |

## Contexto

A EFT prevê túnel SSH e proxy, e nada disso existe. Sem eles, bancos atrás de um bastion não conectam. A EFT §23.2 pede bibliotecas maduras. O TLS precisa continuar validando o nome real do servidor mesmo quando o driver conecta em `127.0.0.1`.

## Opções consideradas

1. **SSH.NET** (Renci.SshNet, MIT): no processo, igual no Windows e no Linux, encaminhamento local e dinâmico, saída por proxy SOCKS4/5 ou HTTP, conferência da chave do servidor. Não usa o agente SSH, não lê `~/.ssh/config`, não faz ProxyJump.
2. **`ssh` do sistema**: usa agente e configuração do usuário. No Windows é recurso opcional, senha sem interação exige `SSH_ASKPASS` e programa auxiliar, há corrida pela porta local e a saída é texto.
3. **Relé SOCKS próprio** para drivers TCP: protocolo escrito por nós, contra a EFT §23.2.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 1, só no projeto novo `src/Infrastructure/Networking` (regra de arquitetura), atrás da porta `ITunnelFactory`.
- Um túnel por perfil, com contagem de referências, keepalive e porta efêmera só em `127.0.0.1`.
- O perfil ganha `NetworkRoute` (direto, SSH ou SOCKS) numa coluna `network_route`, não em `ProviderOptions`.
- TCP com um host (PostgreSQL, SQL Server, MySQL/MariaDB, Oracle, Firebird, Redis/Valkey de um nó, Db2): encaminhamento local. O conector recebe o endereço local e o nome real para o TLS. **Driver que não permita conferir o nome real recusa `verify-full` pelo túnel**, sem rebaixar em silêncio.
- HTTP (CouchDB, Couchbase, Cosmos, DynamoDB): proxy `socks5://` sobre o encaminhamento dinâmico.
- MongoDB: SOCKS5 do driver; sem isso, só `directConnection`. Cassandra e Redis em cluster ou sentinel: não suportados na v1. SQLite e DuckDB: não se aplica.
- Identidade da nuvem (ADR-031): o token é assinado para o endereço real; o tráfego de autenticação não passa pelo túnel.
- Backup por programa (ADR-059): o programa recebe o endereço local; onde não der para conferir o nome real, `verify-full` é recusado.
- Segredos: o `SecretReference` único vira espaços nomeados (banco, SSH ou frase-senha, proxy). Duplicar copia, excluir apaga, exportar não leva.
- Chave do servidor em `ssh_known_hosts` (algoritmo e SHA-256). Primeira conexão pede confirmação; **chave alterada falha sempre**, sem botão para aceitar.
- `ssh-rsa` (SHA-1) e DH group1 desligados.
- SOCKS direto vale só para o salto SSH, os conectores HTTP e o MongoDB.

## Detalhamento

| Camada | Mudança |
|---|---|
| Domain | `NetworkRoute` (tipo, host, porta, usuário, autenticação, caminho da chave, proxy) |
| Persistence | migration: `network_route`, `ssh_known_hosts`, segredos nomeados |
| Application.Abstractions | `ITunnelFactory`; `ConnectionOptions.TransportEndpoint` e `TlsServerName`; `ConnectorDescriptor.Network` |
| Infrastructure/Networking | projeto novo, único com `Renci.SshNet` |
| Engines/Connectivity | `TunnelManager`, integrado ao `SessionManager` e à reconexão (túnel reaberto antes da sessão) |
| Presentation | aba "SSH/Proxy" na janela de conexão, confirmação da chave do servidor, textos pt-BR e en |

Riscos: algoritmos fracos desligados; o log nunca leva o endereço com usuário; a porta local é visível a outros usuários da máquina.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

A porta local fica acessível a outros processos da máquina; a autenticação do banco continua valendo, e isso é documentado. Pacote novo (e o que ele trouxer) em `Directory.Packages.props` e `THIRD-PARTY-NOTICES.md`. Migration no banco local.

## Validação

PoC antes do código: callbacks de TLS do Npgsql, MySqlConnector e SqlClient nas versões travadas, SOCKS5 do driver do MongoDB e dependências transitivas do SSH.NET (nada disso foi verificado). Integração no CI Ubuntu com OpenSSH em container (`MDA_TEST_SSH`): chave alterada, chave com frase-senha, queda com reconexão e com transação aberta, backup pelo túnel.

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. SOCKS direto para os demais drivers TCP: recomendação **adiar**.
2. Agente SSH, ProxyJump e 2FA: recomendação **fora da v1**.
3. Importar `~/.ssh/known_hosts`: recomendação **não**.

## Complemento de 28/12/2026: o que foi implementado

- Pacotes: SSH.NET 2026.0.1 (MIT), que traz BouncyCastle.Cryptography 2.7.0.
- A PoC separada prevista em "Validação" **não foi feita**: os caminhos foram escritos direto sobre as APIs dos drivers. PostgreSQL usa `SslClientAuthenticationOptionsCallback` com `TargetHost`; MySQL/MariaDB, `SslMode=Required` com callback próprio nos modos de verificação; SQL Server, `HostNameInCertificate` e `ServerSPN`; MongoDB, `Socks5ProxySettings`. O CI só exercita o túnel sem TLS, então esses caminhos de TLS ainda não foram conferidos contra um servidor.
- Azure SQL ficou sem rota.
- Os conectores HTTP usam um `IWebProxy` próprio, porque o `WebProxy` do .NET ignora o proxy para endereços de loopback.
- O SOCKS dinâmico sobre o túnel não tem autenticação: outros processos do computador podem usá-lo enquanto a conexão está aberta.
- Backup por programa: PostgreSQL usa `PGHOSTADDR` e mantém `PGHOST` para o certificado; MySQL/MariaDB recusam `verify-full`; `mongodump` é recusado em conexão com rota.
- A integração com OpenSSH ficou em `Integration.Desktop` (`MDA_TEST_SSH`), não num projeto próprio. Cobre confirmação da chave, senha, chave com frase-senha, chave alterada e queda com e sem transação. O backup pelo túnel não é testado no CI.

