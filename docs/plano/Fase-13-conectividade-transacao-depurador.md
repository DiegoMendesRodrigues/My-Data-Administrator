# Fase 13 — Transação manual, túnel SSH, ODBC e depurador PL/pgSQL

**Status:** ADRs 088 a 091 aprovados em 27/12/2026; **encerrada no código** em 28/12/2026, com o aceite manual pendente (`Fase-13-aceite.md`).

## Objetivo e ordem

Transação manual (96 e 97), SSH e SOCKS (98 a 100), ODBC (101 a 103), depurador (104 a 107) e aceite (108). A transação vem primeiro porque amplia a correção do `BEGIN` digitado; os outros blocos são independentes.

Toda sprint termina com `restore --locked-mode`, `build`, `format --verify-no-changes`, testes, textos em pt-BR e en, atalhos no `ShortcutRegistry` e documentação.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

As seis regras valem para **todas as sprints** abaixo; cada uma só está pronta se as cumprir.

## Sprints

### Sprint 96 — Transação manual: núcleo

ADR: 089. Depende de: correção do BEGIN na sessão principal.

- Conferir o teste da correção do `BEGIN`
- `StatementKind.TransactionControl` no classificador
- `ISessionTransactionUseCases` e início preguiçoso na primeira escrita
- Estado da transação no `AdoNetSession`; `@@TRANCOUNT` no SQL Server
- Recusa de grade, importação, transferência e administração com transação aberta

**Interface:** sem tela nova; recusas das outras operações aparecem como falha com ícone.

**Reaproveitar (conferir antes de criar):** `SessionTransactions`, `AdoNetSession`, `ConservativeStatementClassifier`, `AuditRecorder`.

**Segurança:** nenhuma reconexão com transação aberta; Commit nunca repetido.

**Testes:** classificador (`BEGIN TRAN`, `START TRANSACTION`, bloco T-SQL); contrato por conector: confirmar, desfazer, queda forçada, DDL com commit implícito.

**Pronto quando:** nenhuma transação aberta é perdida em silêncio.

### Sprint 97 — Transação manual: interface

ADR: 089. Depende de: 96.

- Botão Auto-commit, Commit, Rollback e nível de isolamento
- Indicador na barra de status e aviso por tempo
- Diálogo ao fechar aba, sessão ou aplicativo
- Auditoria `transaction.*`

**Interface:** botões com ícone na barra do editor, itens no menu Editor SQL, progresso em Commit e Rollback, aviso com ícone.

**Reaproveitar (conferir antes de criar):** `SessionWorkspaceViewModel`, barra de status, `OperationPanel`, `ConfirmationBox`.

**Segurança:** auditoria sem texto de SQL.

**Testes:** smoke do fechamento com transação aberta.

**Pronto quando:** o fluxo completo funciona pela interface.

### Sprint 98 — SSH: PoC e infraestrutura

ADR: 088. Depende de: —.

- PoC de TLS com nome real (Npgsql, MySqlConnector, SqlClient) e SOCKS5 do MongoDB
- Projeto `Infrastructure/Networking`, pacote e avisos de terceiros
- Porta `ITunnelFactory`, `TunnelManager`, migration e segredos nomeados

**Interface:** sem tela nova.

**Reaproveitar (conferir antes de criar):** `ISecretStore`, `SecretKeys`, migrations e repositórios existentes; porta nova só para o túnel.

**Segurança:** porta só em 127.0.0.1; algoritmos fracos desligados.

**Testes:** túnel contra OpenSSH em container; chave alterada falha.

**Pronto quando:** PoC registrada no ADR.

### Sprint 99 — SSH: conectores

ADR: 088. Depende de: 98.

- Encaminhamento local nos conectores TCP e nome real no TLS
- Proxy `socks5://` nos HTTP e no MongoDB
- Declaração `ConnectorDescriptor.Network` por conector
- Reconexão reabrindo o túnel

**Interface:** etapa "abrindo túnel" na barra de progresso da conexão; falha com o motivo.

**Reaproveitar (conferir antes de criar):** fábricas de conexão, `TlsMaterial`, `SessionManager`.

**Segurança:** nunca rebaixar `verify-full`.

**Testes:** PostgreSQL e MySQL atrás do SSH no CI; queda com e sem transação.

**Pronto quando:** `verify-full` funciona ou é recusado com o motivo.

### Sprint 100 — SSH e SOCKS: tela e backup

ADR: 088. Depende de: 99.

- Aba SSH/Proxy e confirmação da chave do servidor
- Remover chave confiada nas preferências
- Backup por programa pelo túnel
- Matriz e `docs/connectors/`

**Interface:** aba SSH/Proxy na `ConnectionWindow` no padrão das abas existentes; progresso ao testar; confirmação da chave com ícone.

**Reaproveitar (conferir antes de criar):** `ConnectionEditorViewModel`, `ITestConnectionSettingsUseCase`, `ExternalToolRunner` no backup.

**Segurança:** chave alterada falha; senhas mascaradas.

**Testes:** backup pelo túnel; duplicar e excluir conexão com segredos.

**Pronto quando:** usável sem editar arquivo algum.

### Sprint 101 — ODBC: execução

ADR: 090. Depende de: —.

- Projeto `Connectors/Relational/Odbc` e provedor no host
- Testar, abrir, executar e cancelar
- Classificador e somente leitura Parcial

**Interface:** progresso e cancelamento na execução.

**Reaproveitar (conferir antes de criar):** `Connectors/Isolation`, `ConnectorHost`, `Relational.Common`.

**Segurança:** senha injetada só no host; string de conexão fora do log.

**Testes:** unixODBC e psqlODBC no CI; queda do driver.

**Pronto quando:** executa e cancela pelo host.

### Sprint 102 — ODBC: metadados e dados

ADR: 090. Depende de: 101.

- Explorador por `GetSchema`
- Abrir dados lendo em fluxo
- Exportação

**Interface:** explorador, grade e exportação existentes, com progresso.

**Reaproveitar (conferir antes de criar):** `RelationalMetadataProvider`, `RelationalBrowseBuilder`, `ExportDataUseCase`.

**Segurança:** somente leitura bloqueia pelo classificador.

**Testes:** contrato do que for declarado.

**Pronto quando:** capacidades batem com os testes.

### Sprint 103 — ODBC: perfil e documentação

ADR: 090. Depende de: 102.

- Lista de drivers e DSN no Windows e no Linux
- Dialeto de referência no perfil; recusa de senha nas opções
- `docs/connectors/odbc.md` e matriz

**Interface:** campos ODBC no passo existente da `ConnectionWindow`.

**Reaproveitar (conferir antes de criar):** `ConnectionEditorViewModel`, documentação dos conectores.

**Segurança:** `PWD` recusado nas opções.

**Testes:** leitura da lista nos dois sistemas.

**Pronto quando:** perfil criado só pela interface.

### Sprint 104 — Depurador: PoC

ADR: 091. Depende de: —.

- Aviso ao vivo no Npgsql, advisory locks, abortar e quedas
- Corpus de funções PL/pgSQL
- Imagem com `pldebugger` no CI

**Interface:** sem tela.

**Reaproveitar (conferir antes de criar):** `AdoNetSession`, `SqlLexer`.

**Segurança:** valores de variáveis fora de qualquer log.

**Testes:** PostgreSQL 13 a 17.

**Pronto quando:** decisão de seguir ou parar registrada no ADR-091.

### Sprint 105 — Depurador: scanner e instrumentação

ADR: 091. Depende de: 104 aprovada.

- Scanner de blocos PL/pgSQL em `Engines/Sql`
- Instrumentador que mantém as linhas
- Recusas e avisos do ADR

**Interface:** sem tela.

**Reaproveitar (conferir antes de criar):** `SqlLexer` e `SqlLexerProfile`; nada de um segundo lexer.

**Segurança:** na dúvida, recusar.

**Testes:** corpus com resultado igual ao da função original.

**Pronto quando:** nenhum corpo instrumentado errado aceito.

### Sprint 106 — Depurador: porta e casos de uso

ADR: 091. Depende de: 105.

- `IRoutineDebugProvider` com os dois mecanismos
- Duas sessões, máquina de estados, desfazer ao fim
- Auditoria `debug.session`

**Interface:** progresso ao preparar e ao encerrar a depuração.

**Reaproveitar (conferir antes de criar):** `SessionManager`, `IConfirmationTokens`, `RiskEvaluator`, `AuditRecorder`.

**Segurança:** transação desfeita por padrão; nada deixado no servidor.

**Testes:** parada, passo, variáveis, abortar, queda do alvo.

**Pronto quando:** depura nos dois mecanismos sem deixar objeto no servidor.

### Sprint 107 — Depurador: tela

ADR: 091. Depende de: 106.

- Página Depurar: fonte, margem de paradas, passo, continuar
- Variáveis, pilha (pldebugger) e avisos
- Atalhos com escopo próprio; motivo quando indisponível

**Interface:** item "Depurar" com ícone no menu e na árvore; página no padrão das internas; falhas e fim com ícone.

**Reaproveitar (conferir antes de criar):** margem dos marcadores, editor, `OperationPanel`, `ConfirmationBox`.

**Segurança:** confirmação em produção; bloqueio em somente leitura.

**Testes:** smoke da página.

**Pronto quando:** o modo em uso fica visível.

### Sprint 108 — Aceite da fase

ADR: 088 a 091. Depende de: 96 a 107.

- Acessibilidade da margem e dos indicadores
- Revisão de segurança (logs, segredos, SSH)
- `Fase-13-aceite.md` com o roteiro manual, inclusive serviços gerenciados

**Interface:** conferir ícones, progresso e mensagens de todas as telas da fase.

**Reaproveitar (conferir antes de criar):** testes de menus e atalhos existentes.

**Segurança:** revisão de segurança e busca de código duplicado.

**Testes:** suíte completa no Windows e no Ubuntu.

**Pronto quando:** aceite escrito e pendências registradas.

## Riscos

- Driver que não permite conferir o nome do servidor pelo túnel.
- Scanner PL/pgSQL aceitar um corpo que instrumente errado.
- Valores de variáveis vazarem para o log do servidor ou do driver.
- Bloqueios presos durante a depuração em produção.

## Pendências antes de implementar

Incluir o requisito do depurador na EFT 1.5.

## Andamento em 27/12/2026

Sprints 96 e 97 (controle manual de transação) feitas, conferidas com fakes e SQLite.

Sprints 98 a 100 (túnel SSH e proxy SOCKS, ADR-MDA-088) feitas em 28/12/2026. O túnel é conferido no CI contra um servidor OpenSSH; o que não foi conferido está no complemento do ADR e no roteiro abaixo.

Roteiro de aceite manual do SSH (pendente):

1. Criar conexão PostgreSQL por um bastion, conferir a impressão digital, testar e abrir.
2. Repetir com chave privada com frase-senha.
3. Trocar a chave do servidor, ver a recusa, remover a antiga em Preferências e confiar na nova.
4. `verify-full` pelo túnel em PostgreSQL, MySQL e SQL Server.
5. MongoDB e CouchDB por um proxy SOCKS5, e SSH atrás de um proxy HTTP.
6. Backup e restauração pelo túnel.
7. No Linux, permissões do arquivo da chave.

Sprints 101 a 103 (ODBC, ADR-MDA-090) feitas em 28/12/2026, conferidas com o driver do SQL Server contra o LocalDB e, no CI, com o psqlODBC. Roteiro de aceite manual (pendente): criar um perfil só pela interface no Windows e no Linux, com um DSN e com um driver; Linux sem unixODBC; cancelar uma consulta longa; exportar.

A Sprint 104 (prova de conceito) e as Sprints 105 a 107 (scanner, porta, casos de uso e tela do depurador, ADR-MDA-091) foram feitas em 28/12/2026. A instrumentação é conferida no CI principal; o `pldebugger`, no workflow `Debugger`. A Sprint 108 deixou o roteiro em `Fase-13-aceite.md`; o aceite manual está pendente.

Fora do que o plano previa entregar: a tela não mostra a pilha de chamadas, pois nenhum dos modos entra nas rotinas chamadas; no modo `pldebugger`, continuar é uma sequência de passos (para que pausar e marcar pontos funcionem com a rotina rodando), o que é lento em laços longos.
