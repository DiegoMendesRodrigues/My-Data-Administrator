# IBM Db2 (`db2`)

Conector relacional para o **Db2 LUW 11.1 ou superior**. Decisões: [ADR-MDA-040](../ADR/ADR-MDA-040-driver-db2.md) (driver), [ADR-MDA-039](../ADR/ADR-MDA-039-provedor-ado-net-remoto.md) (provedor remoto), [ADR-MDA-004](../ADR/ADR-MDA-004-isolamento-de-conectores-nativos.md) (processo auxiliar) e [ADR-MDA-002](../ADR/ADR-MDA-002-distribuicao-e-atualizacao-de-drivers.md) (a biblioteca da IBM não é redistribuída).

## Requisito: o cliente IBM

O aplicativo **não traz** o driver da IBM. Instale o *IBM Data Server Driver* (o pacote que contém `IBM.Data.Db2.dll` e o `clidriver`) e informe a pasta na opção `client_path` do perfil. Sem isso a conexão falha com `db2.client_missing` e a mensagem explica o que fazer. O driver roda num processo auxiliar (`connector-host`), um por sessão: se ele cair, só aquela sessão se perde.

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 50000). Nunca usuário ou senha. |
| Banco/catálogo | **Nome do banco** (obrigatório), por exemplo `SAMPLE`. |
| Autenticação | Usuário e senha (senha no cofre do sistema; ela só viaja para o processo auxiliar pelo canal local, nunca por argumento, ambiente ou arquivo). |
| TLS | Quando exigido, `Security=SSL` (o servidor precisa de uma porta SSL). |
| Opção `client_path` | Caminho completo da pasta do cliente IBM (opcional se o sistema já o encontra). Não é segredo. |

## Capacidades

Metadados por `SYSCAT` (esquemas, tabelas, views, MQTs, sequências, funções, procedimentos, colunas, índices, restrições e gatilhos), abrir dados, edição, importação, exportação, leitura de esquema, transferência de tabela, esvaziar/excluir tabela, criar/excluir índice. A matriz completa está em [README.md](README.md).

## Editor SQL

Dialeto `db2`: corpos `BEGIN ... END` (SQL PL) são uma instrução só. Parâmetros por nome (`@nome`).

## Somente leitura

O Db2 não tem sessão somente leitura: cada comando roda numa transação que é sempre desfeita (o DDL do Db2 também é transacional). O classificador de instruções bloqueia a escrita antes; a autorização final é dos privilégios do usuário.

## Limitações

- **Comparar e sincronizar esquema não geram script para o Db2** (`schema.sync` Não suportado): o DDL não foi validado contra um servidor real.
- Criação de banco: não é feita pela conexão; a pasta "Bancos de dados" mostra o comando `db2 create database` para copiar (ADR-MDA-092).
- Criar e renomear tabela pelo explorador são `Parcial` pelo mesmo motivo; `TRUNCATE ... IMMEDIATE` não roda numa transação que já alterou a tabela.
- O script de criação de tabela é reconstruído das colunas e da chave primária (sem `db2look`); views, rotinas e gatilhos vêm do texto guardado no catálogo.
- O cancelamento depende de o driver obedecer à interrupção; se não obedecer em 5 s, o processo auxiliar é encerrado e a sessão se perde.
- **Verificado só pelo contrato**: a suíte (`MDA_TEST_DB2`, `MDA_TEST_DB2_CLIENT`) passou em 30/12/2026 contra o Db2 Community em container, pelo workflow `db2.yml`. O restante do conector não foi exercitado num Db2 real, e o aceite manual é do responsável.
- No Linux o cliente da IBM precisa da `libxml2.so.2`; sem ela o aplicativo informa que o cliente não foi encontrado.

## Ferramentas de dados (Fase 11)

Sem busca no banco e sem mapa. A transferência em lote só usa tabelas que já existem. Comparação de dados e gerador usam as mesmas portas dos demais relacionais, mas, **nunca foram executados contra um Db2 real**. Veja [README.md](README.md#ferramentas-de-dados-fase-11).

## Tela de tabela

Cria, altera e copia tabelas (Parcial: a tela nunca foi executada contra um Db2). Excluir coluna, mudar obrigatoriedade ou tipo (exceto aumentar `VARCHAR`/`VARGRAPHIC`) deixaria a tabela esperando `REORG`, e a tela bloqueia. Descrições têm até 254 bytes; `FOR BIT DATA` não é aceito. Comparar e sincronizar esquema seguem não suportados.
