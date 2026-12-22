# ADR-MDA-040 — Driver do conector IBM Db2

| Campo | Valor |
|---|---|
| Status | Aprovado (execução da Sprint 42, autorizada pelo responsável em 2026-12-21; sem validação em servidor Db2 real) |
| Data | 2026-12-21 |
| Requisitos | EFT §9.5 e §21.6; ADR-MDA-002, ADR-MDA-004, ADR-MDA-007, ADR-MDA-039 |

## Contexto

O Db2 depende de uma biblioteca nativa proprietária (o `clidriver` da IBM). O ADR-MDA-002 decidiu que ela **não é redistribuída**: o usuário instala o cliente e o perfil guarda só o caminho. O pacote NuGet `Net.IBM.Data.Db2` traz o `clidriver` dentro e exige uma licença do Db2 Connect em arquivo; distribuí-lo com o aplicativo seria redistribuição. O ADR-MDA-004 manda a biblioteca nativa rodar fora do processo do aplicativo, e o ADR-MDA-039 definiu o provedor ADO.NET remoto.

## Decisão

1. **Nenhum pacote do driver IBM entra no repositório.** O host auxiliar (`MyDataAdministrator.ConnectorHost`) carrega o provedor gerenciado `IBM.Data.Db2.dll` por reflexão, **da pasta que o usuário informa** na opção do perfil `client_path` (a mesma pasta entra na busca de bibliotecas nativas do host e só dele). Só o par fixo (`db2` → `IBM.Data.Db2` / `IBM.Data.Db2.DB2Factory`) é carregável; a pasta vem do aplicativo (variável `MDA_CLIENT_DIR` do processo filho), nunca de mensagem do canal.
2. **O conector é relacional comum** (`src/Connectors/Relational/Db2`, `Connector.Db2`): `Db2ConnectionFactory` devolve um `RemoteDbConnection`; metadados, leitura de esquema, navegação, edição, importação, exportação e transferência usam `Connectors.Relational.Common`. Catálogo por `SYSCAT`. O conector não referencia o driver IBM nem pacote novo.
3. **Falta do cliente é erro tipado** (`db2.client_missing`, categoria `Dependency`) com a instrução de instalar o cliente e preencher `client_path`; nunca há fallback.
4. **Somente leitura:** o Db2 não tem sessão somente leitura. Cada comando roda numa transação sempre desfeita (o DDL do Db2 também é transacional, então nada persiste); o classificador de instruções continua sendo a primeira barreira.
5. **Dialeto `db2`** no SQL Engine: corpos `BEGIN ... END` mantêm os `;` (como no Firebird). Parâmetros por nome (`@nome`). Paginação por `OFFSET ... FETCH`.
6. **Escrita de esquema (comparar e sincronizar) fica `Unsupported`:** o DDL do Db2 não pôde ser validado contra um servidor real nesta sprint, e gerar DDL não testado para execução em produção não é aceitável. As ações administrativas (criar, renomear, esvaziar e excluir tabela; criar e excluir índice) geram texto simples, passam pela prévia e confirmação do ADR-MDA-020 e ficam `Partial` quando dependem de comportamento não validado.
7. **Teste de contrato** (`Db2ConnectorContractTests`) usa `MDA_TEST_DB2` (`host:porta;banco;usuário;senha`) e `MDA_TEST_DB2_CLIENT` (pasta do cliente IBM). Sem as duas variáveis é pulado; como o cliente IBM não é redistribuído, a suíte **não roda no CI público**.

## Consequências

- O usuário instala o cliente IBM (o *Data Server Driver*, que traz `IBM.Data.Db2.dll` e o `clidriver`) e informa a pasta no perfil.
- Nenhum risco de licença por redistribuição; nenhuma dependência nova a vigiar no `dependencies.yml`.
- Risco aceito e declarado: **nada do Db2 foi executado contra um servidor real** por quem implementou. O que foi provado é o isolamento do host (20 testes com SQLite no papel do driver), a geração de comandos, o mapeamento de erros e a conexão. A primeira validação real é aceite manual do responsável.
