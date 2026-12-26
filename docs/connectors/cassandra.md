# Apache Cassandra (`cassandra`)

Conector de família distribuída, **somente leitura**. Decisão: [ADR-MDA-035](../ADR/ADR-MDA-035-driver-cassandra.md). Driver: `CassandraCSharpDriver` 3.23 (Apache 2.0).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 9042); vários pontos de contato separados por vírgula. Nunca usuário ou senha. |
| Banco/catálogo | Keyspace opcional. |
| Autenticação | Nenhuma ou usuário e senha (senha no cofre). |
| TLS | Quando exigido, com validação do certificado. |

## Editor

CQL com uma única instrução `SELECT` por execução; qualquer outra coisa é recusada antes de chegar ao servidor. `SELECT` sem a chave de partição pode exigir `ALLOW FILTERING`, e o servidor avisa quando for o caso.

## Limitações

- Somente leitura; sem exportação, edição, importação, transferência ou administração.
- Abrir dados pagina descartando as primeiras linhas (CQL não tem `OFFSET`), então páginas muito adiante custam mais; sem ordenação por coluna.
- Cancelar não interrompe a consulta no servidor.
- Não verificado em Cassandra real localmente: a integração roda no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).
