# ADR-MDA-064: Cópia dos dados de um banco inteiro

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: "Substituir os dados do destino" vem marcada e apaga linhas após a confirmação; não foi executado contra MariaDB nem PostgreSQL.
- Data: 23/12/2026
- Requisitos: RF-MDA-043, RF-MDA-044
- Complementa: ADR-MDA-026 e ADR-MDA-027

## Contexto

O usuário precisa levar um banco para outro servidor, inclusive de outro tipo (MariaDB para PostgreSQL). A página Comparar já cria a estrutura e a página Transferir copia uma tabela por vez.

## Decisão

1. A página Comparar ganha "Copiar dados": copia as linhas de todas as tabelas da conexão desejada para as mesmas tabelas da conexão atual. A confirmação de aplicar a estrutura avisa que os dados vêm junto, e a cópia roda em seguida, sem uma segunda pergunta.
2. A cópia só preenche tabelas vazias: nada é sobrescrito; as que já têm linhas são deixadas como estão e citadas no resultado (se todas têm, a cópia é recusada). Todas as tabelas da origem precisam existir no destino, com todas as colunas.
3. A ordem segue as chaves estrangeiras do destino. Um ciclo entre tabelas é recusado (`copy.foreign_key_cycle`).
4. Uma única transação no destino; falha ou cancelamento não deixa nada. No PostgreSQL, MySQL e MariaDB a origem é lida numa transação `REPEATABLE READ` (mesma fotografia; `IDatabaseConnector.SnapshotIsolationLevel`). Duas sessões da mesma conexão são recusadas.
5. Sempre com confirmação (token ligado às tabelas e contagens), Security Engine como escrita, somente leitura bloqueia, auditoria `data.transfer` sem valores.
6. Identidade: PostgreSQL ajusta a sequência depois; SQL Server usa `SET IDENTITY_INSERT`.
7. Data zero do MySQL vira nulo, e o relatório diz quantas. No PostgreSQL o texto inserido vai sem tipo, para a coluna decidir (uuid, jsonb, enum).
8. Entre dialetos diferentes, o `CREATE TABLE` não nomeia restrições e prefixa o índice com a tabela.

## Limitações conhecidas

- Linha que referencia outra da própria tabela só entra se a referenciada vier antes pela ordem da chave primária.
- Colunas geradas não são detectadas: o banco recusa o `INSERT` e tudo é desfeito.
- Valores que o driver não converte chegam como texto `<tipo>` (tipos geométricos, por exemplo).
- Views, procedimentos, gatilhos e usuários não são copiados.
- Testado de SQLite para SQLite e entre bancos SQL Server (LocalDB). Não foi executado contra MariaDB ou PostgreSQL reais.

## Substituir os dados do destino (23/12/2026)

Pedido pelo responsável pelo produto. Opção desmarcada por padrão na página Comparar; sem ela a regra anterior vale (só tabelas vazias). Marcada, as tabelas do destino com linhas são esvaziadas (`DELETE`, filhas primeiro) na mesma transação que traz as linhas novas, avaliada como operação destrutiva e sempre confirmada, com a lista das tabelas e a contagem de linhas que saem, também quando a cópia vem depois da sincronização. A cópia é recusada (`copy.referenced_by_other_table`) se uma tabela que só existe no destino referenciar uma das esvaziadas. O resultado aparece por tabela na tela e no log (sem valores).

A confirmação vale 2 minutos até o momento em que o usuário responde: o tempo de contar as tabelas de novo, que em servidores remotos passa de um minuto, não conta. Toda chamada termina no log com `Copy ended: <resultado>`; de uma exceção inesperada (`copy.unexpected`) só vai o tipo, pois a mensagem do driver pode ter um valor. Na tela o resultado é sempre SUCESSO ou FALHA com o motivo.

Atualização (23/12/2026, pedido do responsável pelo produto): "Substituir os dados do destino" passa a vir marcada em cada par de conexões; a lista do que sai e a confirmação continuam. A página Comparar ganha "Manter as tabelas que só existem na Estrutura atual", também marcada, que retira do plano os `DROP TABLE` dessas tabelas.
