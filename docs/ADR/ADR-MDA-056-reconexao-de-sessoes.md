# ADR-MDA-056: Reconexão e manutenção de sessões

- Status: Proposto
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

## Alternativas

Só o ping periódico não cobre queda de rede, hibernação nem reinício do servidor.

## Consequências

- Com o aplicativo aberto, a conexão ocupa uma vaga no servidor o tempo todo.
- O reconectar usa o perfil lido na abertura da sessão; se a senha foi trocada depois, o usuário precisa abrir a sessão de novo.
- Reconexão verificada com conexões simuladas; não foi exercitada contra um servidor real.
