# Couchbase (`couchbase`)

Conector de documentos por HTTP (sem pacote). O editor de comandos é somente leitura; documentos, buckets, escopos, coleções e índices são alterados por telas próprias ([ADR-MDA-100](../ADR/ADR-MDA-100-escrita-couchbase.md)). Leitura: [ADR-MDA-036](../ADR/ADR-MDA-036-couchbase.md).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` do gerenciador do cluster (padrão 8091; 18091 com TLS). Nunca usuário ou senha. |
| Banco/catálogo | Bucket opcional. |
| Opção `query_port` | Porta do serviço de consulta (padrão 8093; 18093 com TLS). |
| Autenticação | Usuário e senha (senha no cofre). |

## Editor

Uma instrução SQL++ `SELECT` (ou `WITH … SELECT`) por execução. O que escreve é recusado antes de sair do processo, e o serviço de consulta recebe `readonly: true`. `SELECT RAW` devolve uma coluna `value`. Consultas sem índice utilizável na coleção falham no servidor; crie um índice primário fora do aplicativo.

## Limitações

- Um documento por vez, pela chave (`_id`), sempre confirmado; o CAS lido vai no `WHERE`, e um documento alterado por outra pessoa não é gravado. Conteúdo que não é objeto JSON só pode ser excluído.
- Criar bucket pede só a cota de memória e um administrador do cluster; escopos e coleções exigem o Couchbase 7.0 ou mais; índices SQL++ por campos ou primário.
- Sem importação, transferência nem edição na grade. Nenhuma gravação é repetida.
- Os campos de uma coleção vêm de uma amostra de 100 documentos e exigem um índice utilizável.
- Abrir dados pagina por deslocamento, na ordem da chave do documento (coluna `_id`).
- Não verificado em Couchbase real localmente: a integração roda no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).

## Usuários e permissões (ADR-MDA-104)

- Usuários locais por `/settings/rbac`; os papéis são os do servidor (`papel[bucket]`). No Capella o servidor recusa.
