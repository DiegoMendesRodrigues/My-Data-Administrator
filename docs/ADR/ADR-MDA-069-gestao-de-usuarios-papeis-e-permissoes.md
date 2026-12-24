# ADR-MDA-069 — Gestão de usuários, papéis e permissões

| Campo | Valor |
|---|---|
| Status | Aprovado pelo responsável pelo produto (24/12/2026) |
| Data | 2026-12-24 |
| Requisitos | EFT §5.3 (usuários, grupos, roles e privilégios); RF-MDA-012 a 015; CA-MDA-007 |
| Substitui | — |

## Contexto

A EFT §5.3 pede gerenciar usuários, grupos, roles e privilégios. Nenhum `RF-MDA-*` descreve esse escopo: os RF-MDA-012 a 015 definem só a forma (ações conforme capacidades e permissões, prévia, confirmação, "não suportado" diferente de "sem permissão"). A experiência desejada é a do DBeaver: pasta de segurança na árvore, aba de edição, alterações pendentes e prévia do SQL antes de aplicar.

O tema mexe com senhas, com o próprio acesso do usuário e com bancos de modelos muito diferentes.

## Opções consideradas

1. **Editor estruturado com porta própria no conector** — prévia, aviso de perda de acesso e senha sob controle; mais código por banco.
2. **Só SQL no editor** — nada a construir, mas a senha fica no editor, nos rascunhos e no histórico, sem prévia estruturada nem aviso.

## Decisão

Opção 1.

### Porta e capacidades

- `IAccessControlProvider` em `IDatabaseConnector.AccessControl` (membro padrão `null`). O nome evita a palavra "Security", já usada pelo cofre e pelo Security Engine; na interface a pasta se chama "Segurança".
- Caso de uso `IAccessControlUseCases` (`Application/Access`), DTOs em `Application.Contracts.Access`, implementação comum em `Relational.Common/Access`.
- Leitura como no monitoramento: o conector gera os comandos de catálogo e interpreta as linhas; nenhum tipo do driver sai dele.
- Escrita por uma lista fechada de alterações (criar, alterar e excluir principal, definir senha, conceder e revogar papel e privilégio), que vira um script de passos, cada um com alvo e a marca de destrutivo. Nomes validados e identificadores citados (ADR-MDA-020); nunca `CASCADE`.
- Três chaves novas: `access.read`, `access.principals.write`, `access.privileges.write`. Porta nula se e somente se as três forem `Unsupported`.

### Interface

- Pasta "Segurança" na árvore: Usuários e Papéis; no SQL Server, Logins e papéis do servidor e, por banco, usuários e papéis.
- Aba com Geral, Papéis e Privilégios (árvore esquema e objeto com caixas), alterações pendentes, prévia e Aplicar.
- Só concessões diretas são editáveis. O que vem por herança ou de `PUBLIC` aparece somente leitura, com a origem. Privilégio efetivo, quando mostrado, é o que o servidor informa; o aplicativo não o calcula.
- A caixa do esquema concede o privilégio do esquema. "Aplicar a todas as tabelas" gera um `GRANT` por tabela, revisável, com limite de 500 passos.
- Privilégios por coluna e default privileges são lidos e sinalizados, mas não editados.
- Atalhos e menus novos entram no `ShortcutRegistry`.

### Senha

- A prévia, a cópia, a auditoria e os erros só conhecem o script mascarado (`'********'`). O texto real é gerado apenas na aplicação.
- A execução não passa pelo `ExecuteQueryUseCase` (sem histórico nem rascunho). O erro do driver não pode carregar o texto da instrução.
- O token de confirmação usa o hash do script mascarado junto com um HMAC das senhas, com chave aleatória só em memória. Nunca se grava o hash de um texto que contenha a senha.
- PostgreSQL (10 ou superior): envia-se o verificador SCRAM-SHA-256, calculado no conector.
- SQL Server e MySQL/MariaDB: literal citado pelo dialeto, sem NUL nem caracteres de controle. **A confirmar:** como o servidor mascara esses comandos nos logs e o tratamento da barra invertida no MySQL (`NO_BACKSLASH_ESCAPES`).
- A senha digitada existe só enquanto o formulário está aberto (não se promete apagá-la da memória), é pedida duas vezes e não vai para o cofre. Se o usuário alterado for o da própria conexão, o aplicativo avisa e oferece atualizar o cofre, com consentimento.

### Risco e confirmação

- Intenção administrativa: confirmação **sempre**. Excluir e revogar são destrutivos.
- Aviso destacado ao revogar algo do próprio usuário ou dos papéis dele, tirar o login dele, excluí-lo, mexer em `PUBLIC` ou remover o último superusuário. É aviso, não bloqueio: a autorização é do SGBD.
- Perfil somente leitura: lê, bloqueia a escrita e audita.
- Auditoria `access.apply`: hash do script mascarado, contagem por tipo e nomes dos principais; nunca texto nem senha.

### Atomicidade

| Banco | Comportamento |
|---|---|
| PostgreSQL | Uma transação (`SessionTransactions.CommitAsync`) |
| SQL Server | Usuários, papéis e `GRANT` em transação. **A confirmar em teste:** comandos de login dentro de transação; se não puderem, rodam antes e o resultado pode ser parcial |
| MySQL e MariaDB | Commit implícito: um passo por vez, para na primeira falha e informa aplicação parcial |

### Fases

1. PostgreSQL somente leitura.
2. PostgreSQL: papéis e privilégios.
3. PostgreSQL: criar, alterar e excluir usuários e senha.
4. SQL Server.
5. MySQL e MariaDB (`usuário@host`).

### Fora deste ADR

SQLite e DuckDB (sem usuários); bancos não relacionais; Oracle, Firebird e Db2; edição de privilégio por coluna e default privileges; políticas de linha (RLS); `REASSIGN OWNED` e `DROP OWNED`; criação de principais externos (Windows, Entra ID, LDAP); sincronização de usuários entre bancos.

## Consequências

- Atende a EFT §5.3 sem expor senhas em histórico, auditoria ou log.
- Cada banco exige catálogo e testes próprios; serviços gerenciados, com superusuário limitado, podem ficar parciais.
- Os papéis do PostgreSQL valem para o cluster inteiro, e os privilégios, para o banco da sessão: a tela precisa dizer isso. No SQL Server, excluir um login pode deixar usuários órfãos.
- Falta incluir as fases numa sprint em `docs/plano/`.

## Validação

- Unitários: scripts por dialeto, verificador SCRAM contra vetor conhecido, senha ausente da prévia, token que muda com a senha, detecção de perda de acesso.
- Vazamento: senha ausente de auditoria, histórico, rascunhos e log.
- Contrato (PostgreSQL, SQL Server, MySQL, MariaDB): papéis descartáveis removidos ao fim, login real com a senha definida (com aspas e barra invertida), revogação com dependentes e os pontos a confirmar.
- Matriz de capacidades e teste de arquitetura da porta.

## Notas da implementação (24/12/2026)

- SQL Server: confirmado no LocalDB que `CREATE LOGIN`, `ALTER LOGIN`, `CREATE SERVER ROLE` e `ALTER SERVER ROLE` participam da transação (teste `SqlServerAccessControlTests`); a aplicação é atômica.
- MySQL: a barra invertida é escapada conforme o `sql_mode` da sessão. **Continua a confirmar** o mascaramento da senha nos logs do servidor, no SQL Server e no MySQL.
- Desvios: concessão por formulário (tipo, esquema, objeto e privilégio) no lugar da árvore com caixas; no SQL Server, usuários e papéis de banco são os do banco da conexão, numa só lista com o nível indicado; a auditoria guarda o hash do script mascarado, a quantidade de comandos e os nomes dos principais (sem contagem por tipo); ao trocar a senha do próprio usuário da conexão, o aplicativo ainda não oferece atualizar o cofre.
- Azure SQL Database, Aurora DSQL e SingleStore ficam `Unsupported`.

