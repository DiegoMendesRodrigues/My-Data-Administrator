# ADR-MDA-056: Reconexão e manutenção de sessões

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: a reconexão não foi exercitada contra um servidor real.
- Data: 2026-12-22
- Requisitos: RNF-MDA-005

## Contexto

O servidor (MariaDB em hospedagem compartilhada) derruba conexões ociosas. A sessão ficava inutilizável ("The session is not open") até o usuário fechá-la e abri-la de novo.

## Decisão

Vale para os conectores relacionais sobre `AdoNetSession`:

1. **Manter viva**: a cada 45 s, uma sessão ociosa e sem transação recebe um `SELECT` de constante (`AdoNetProvider.PingCommandText`).
2. **Verificar antes de usar**: conexão fechada, ou ociosa há mais de 30 s sem responder ao ping, é aberta de novo antes da operação, com o mesmo `SessionId`. O segredo é relido do cofre a cada vez e não fica na sessão.
3. **Nunca repetir um comando**: uma queda durante a execução devolve o erro; a próxima ação reconecta.
4. **Transação aberta**: não há reconexão silenciosa; a operação devolve `*.connection_lost_in_transaction`.
5. **Aviso**: depois de reconectar, o resultado do editor informa que o estado da sessão (`USE`, variáveis, tabelas temporárias) voltou ao padrão.

Ficam de fora: DuckDB e SQLite (embutidos, sem servidor), Db2 (host auxiliar, nunca executado contra servidor real) e os conectores não relacionais, cujos drivers já reconectam.

## Complemento (2026-12-23)

O registro mostrou `mariadb.session_closed` sem nenhuma sessão fechada: o driver manda o nível de isolamento e o `START TRANSACTION` juntos (*pipelining*), um servidor hospedado respondeu fora de ordem, o driver derrubou a conexão com `MySqlProtocolException` (uma `InvalidOperationException`) e a sessão traduziu isso como "fechada".

6. **Sem pipelining** no MySQL e no MariaDB (`Pipelining = false`): cada transação custa uma ida e volta a mais.
7. **Conexão quebrada não é sessão fechada**: vira `*.connection_lost` (categoria `Network`), com o motivo do driver; a próxima operação reconecta.
8. **Início de transação**: se a conexão quebra ali, a transação é iniciada mais uma vez em outra conexão, pois nada foi escrito.
9. **Cópia de banco**: a análise, que só lê, recomeça uma vez. Uma queda antes do `COMMIT` desfaz a transação, e a cópia inteira recomeça uma vez, só se a nova contagem for igual à confirmada. Uma queda durante o `COMMIT` tem resultado desconhecido (`copy.commit_unknown`): é informada e nunca repetida. Edição, importação, transferência e sincronização seguem a mesma regra com `transaction.commit_unknown` (`SessionTransactions`): cancelar vale até o `COMMIT` ser enviado, nunca depois.
10. **Página Comparar**: a conexão escolhida continua escolhida quando a sessão fecha, e a página abre outra sessão quando precisa. A confirmação não passa para a nova sessão: a página analisa de novo e só segue sem perguntar se o banco, as tabelas e as contagens (ou o script) forem os mesmos. Um script que estava em execução nunca é reenviado.

## Alternativas

Só o ping periódico não cobre queda de rede, hibernação nem reinício do servidor.

## Consequências

- Com o aplicativo aberto, a conexão ocupa uma vaga no servidor o tempo todo.
- O reconectar mantém as configurações lidas na abertura da sessão, mas relê a senha que a conexão tem agora se o endereço, o usuário e a autenticação não mudaram (ADR-MDA-069).
- Reconexão verificada com conexões simuladas; não foi exercitada contra um servidor real.

## Complemento (27/12/2026): transação digitada no editor

O item 4 vale também para a transação que o usuário digita (`BEGIN`, `START TRANSACTION`, `SET autocommit=0`), que o driver não conhece.

- `ITransactionControlDetector` (`Engines/Sql`) lê o efeito de cada instrução e o `DatabaseCommand` o leva à sessão; no SQL Server o conector pergunta `@@TRANCOUNT` e `IMPLICIT_TRANSACTIONS` quando o texto pode encerrar ou esconder uma transação.
- Com a transação digitada aberta não há ping nem keep-alive, outra transação (grade, importação, transferência) é recusada com `*.transaction_open`, e a queda vira `*.connection_lost_in_transaction`: a conexão é fechada e só a operação seguinte reconecta.
- Limites: procedure que abre transação sem fechar não é vista no MySQL e MariaDB, nem, no SQL Server, quando chamada sem `EXEC`. A classificação de leitura ou escrita não mudou.
