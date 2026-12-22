# ADR-MDA-039 — Provedor ADO.NET remoto para conectores isolados

| Campo | Valor |
|---|---|
| Status | Aprovado (execução da Sprint 42, autorizada pelo responsável em 2026-12-21; detalha o ADR-MDA-004 sem alterá-lo) |
| Data | 2026-12-21 |
| Requisitos | EFT §9.5 e §21.6; ADR-MDA-004, ADR-MDA-002, ADR-MDA-007 |
| Substitui | — (refina o item 8 do ADR-MDA-004) |

## Contexto

O ADR-MDA-004 aprova um processo auxiliar por sessão para conectores com biblioteca nativa de terceiros (Db2, Informix) e previa um proxy de `IDatabaseConnector` com o código do conector rodando também no host. Ao desenhar a Sprint 42 apareceu uma forma bem menor: os conectores relacionais já são construídos sobre ADO.NET (`Connectors.Relational.Common`: `AdoNetSession`, `AdoNetQueryExecutor`, `RelationalMetadataProvider`, `AdoNetSchemaReader`). Só a biblioteca nativa precisa ficar do outro lado do canal.

## Decisão

1. **O que atravessa o canal é ADO.NET, não o conector.** A biblioteca `Connector.Isolation` traz um provedor ADO.NET remoto (`RemoteDbConnection`, `RemoteDbCommand`, `RemoteDbDataReader`, `RemoteDbTransaction`, `RemoteDbParameter`) e o servidor do host (`HostServer`). O conector Db2 (e o Informix) é um conector relacional comum, no processo do aplicativo, cuja fábrica de conexões devolve um `RemoteDbConnection` em vez da conexão do driver. Metadados, paginação, dialeto, esquema e capacidades não mudam e não são duplicados no host.
2. **O host é mínimo e sem conhecimento do produto.** Ele recebe a cadeia de conexão e comandos já autorizados, executa no driver e devolve linhas. Não conhece perfil, cofre, histórico, Security Engine, auditoria nem IA, não grava em disco e não registra texto SQL, parâmetros nem a cadeia de conexão. Só carrega drivers de uma **lista fixa** (`DriverCatalog`, no executável `MyDataAdministrator.ConnectorHost`); um identificador fora da lista é recusado.
3. **Protocolo** (versão 1): quadros com tamanho e tipo sobre pipe nomeado (`CurrentUserOnly`, uma só instância, nome aleatório, buffers explícitos de 256 KiB; socket de domínio no Linux). Mensagens: `Hello`, `Open`, `Begin/Commit/Rollback`, `Exec` (leitor, sem resultado, escalar), `Cancel`, `Close`; respostas em fluxo: `ResultStart`, lotes de `Rows`, `ResultEnd`, `Done`, `Fail`, mais `Heartbeat`. Valores em tags tipadas e cultura invariante; tipos fora do conjunto suportado cruzam como texto e a coluna é declarada como texto, de modo que nenhum tipo de driver chega ao pai. Parâmetros só de entrada.
4. **Autenticação e segredo:** o token de sessão (256 bits) vai pelo stdin do host; a cadeia de conexão, com a senha, vai só no quadro `Open`. Nada de segredo em argumento, ambiente ou arquivo. Cada `RemoteDbConnection` tem seu próprio host (um por sessão).
5. **Falhas viram erro tipado** (`RemoteDbException` com `RemoteFailureKind`): `HostStartFailed`, `HostCrashed`, `HostUnresponsive` (sem nenhum quadro, nem `Heartbeat`, por 15 s), `CancelTimeout` (o host não obedeceu ao cancelamento em 5 s e foi morto), `ClientLibraryMissing`, `Protocol` e `Driver` (com SQLSTATE e código nativo, para o `MapException` do conector). O host manda `Heartbeat` por um temporizador próprio enquanto atende um pedido, então uma consulta longa e saudável não é confundida com um travamento.
6. **Integridade (ADR-MDA-007):** o host só inicia se os arquivos listados em `host.sha256`, ao lado do executável, tiverem o hash gravado no build; ausência do manifesto ou diferença impede a partida. O caminho é fixo (`connector-host/` ao lado do aplicativo).
7. **Limites por host:** teto do heap gerenciado (`DOTNET_GCHeapHardLimit`, 1 GiB por padrão) e o caminho da biblioteca nativa do usuário apenas na busca de bibliotecas do processo do host (`PATH` ou `LD_LIBRARY_PATH`), nunca no pai.
8. **Regras da POC-02 incorporadas:** sem `Flush` no pipe; escrita e leitura sem cancelamento por token (o prazo é uma corrida contra o relógio e, vencido, o host é morto); o host libera o pedido antes do último quadro; o host encerra sozinho quando o stdin fecha (pai morto).

## Consequências

- Positivas: o código novo e sensível fica em uma biblioteca de uso geral (`Connector.Isolation`, testável sem Db2, com SQLite como driver de teste); qualquer conector ADO.NET nativo futuro reutiliza o host; o host é pequeno, o que diminui a superfície de ataque.
- Negativas: sem o código do conector no host, qualquer coisa que dependa de tipos do driver precisa cruzar como valor simples (LOBs viram bytes ou texto inteiros por lote; valores muito grandes devem ser limitados pelo conector); o cancelamento depende de o driver oferecer `DbCommand.Cancel`, senão vale o prazo e a morte do host.
- Segurança: o pai ainda carrega o assembly gerenciado do conector, mas **nunca** a biblioteca nativa; um defeito nela fica dentro do host.

## Validação

`tests/Integration/Integration.Isolation` roda 20 testes contra um host real (SQLite no papel do driver): isolamento do processo, tipos, parâmetros, transações, fluxo de 300 mil linhas e parada antecipada, valores de 3 MiB, erro de driver, provedor recusado, host morto, queda nativa, host mudo, consulta longa saudável, cancelamento que o driver não obedece, hosts independentes, encerramento, ausência da cadeia de conexão em linha de comando e arquivos, integridade, limite de memória e órfão. A POC-02 cobre as medidas de latência e vazão.
