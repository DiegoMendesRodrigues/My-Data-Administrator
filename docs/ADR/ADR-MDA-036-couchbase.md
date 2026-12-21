# ADR-MDA-036 — Conector Couchbase por HTTP (serviço de consulta SQL++), somente leitura

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.4 (Couchbase P3), RF-MDA-001 a 007, RF-MDA-030, RNF-MDA-012, RNF-MDA-014; padrão dos ADR-MDA-023, 024, 034 e 035 |

## Contexto

O plano da Fase 6 prevê o `CouchbaseNetClient` para o Couchbase. O Couchbase expõe tudo que o conector precisa por HTTP: o gerenciador do cluster (porta 8091) lista buckets, escopos e coleções, e o serviço de consulta (porta 8093) executa SQL++ por `POST /query/service`, com o parâmetro `readonly`.

## Decisão

1. **Sem pacote.** O conector usa `HttpClient` (como o CouchDB, ADR-MDA-034): o SDK `CouchbaseNetClient` traz um grafo de dependências grande (gRPC, Newtonsoft, DnsClient…) para um conector de leitura que só precisa dos dois serviços HTTP. Se o conector ganhar escrita ou acesso por chave (KV), um novo ADR volta ao SDK.
2. **Endereço.** `host[:porta]` do gerenciador do cluster (8091; 18091 com TLS), nunca esquema, usuário ou senha. A porta do serviço de consulta é 8093 (18093 com TLS) e muda pela opção do provedor `query_port`. O campo banco/catálogo é o bucket opcional (restringe a listagem a ele). Usuário e senha por autenticação básica, com a senha do cofre; TLS validado pelo sistema.
3. **Somente leitura.** Uma só instrução `SELECT` (ou `WITH … SELECT`): `SingleReadGuard` (em `Application.Abstractions`, o mesmo da checagem do Cassandra) recusa o resto antes de o texto sair do processo, e a requisição leva `readonly: true`, de modo que o próprio serviço recusa o que escreve. A requisição também leva `scan_consistency: request_plus`: o padrão (`not_bounded`) não espera o índice alcançar o que acabou de ser gravado, e o usuário veria linhas faltando. O dialeto do SQL Engine é o ANSI.
4. **Metadados.** Buckets, escopos (esquema) e coleções (tabela) pelo gerenciador; os campos de uma coleção são inferidos de uma amostra de 100 documentos (`SELECT META(x).id AS _id, x.* … LIMIT 100`, capacidade Parcial: exige um índice utilizável na coleção). Índices não são listados.
5. **Abrir dados.** `SELECT META(x).id AS _id, x.* FROM `b`.`s`.`c` AS x WHERE … ORDER BY … LIMIT n+1 OFFSET m`, com valores em parâmetros nomeados e nomes de campo entre crases. A chave do documento é a coluna `_id`; nenhum campo é chave para a paginação, que é por deslocamento.
6. **Valores.** Objetos e vetores viram texto JSON; um `SELECT RAW` vira uma coluna `value`.
7. **Cancelamento.** Pelo token do `HttpClient`; o limite de tempo também vai no pedido (`timeout`).
8. **Testes.** Integração contra o Couchbase Server Community 7.6 (`MDA_TEST_COUCHBASE=host;usuário;senha`) no job Ubuntu do CI, com o cluster inicializado por `couchbase-cli`.

## Consequências

- Nenhum pacote novo. A matriz de capacidades ganha o conector `couchbase`.
