# Fase 14: revisão de segurança (30/12/2026)

Revisão do que a Fase 14 mudou (`152bfcd..633e86d`). Substitui a revisão dirigida registrada no encerramento, que cobriu só o somente leitura, os logs e o TLS.

## O que foi lido

- Casos de uso de escrita, confirmação, auditoria e somente leitura (`Application/ItemEditing`, `Admin`, `Access`, `Catalog`, leitura de valor, mudança de chave).
- Escritores não relacionais: documentos, chaves e containers de MongoDB, Redis, CouchDB, Couchbase, Cassandra, DynamoDB e Cosmos DB, e a montagem de caminhos HTTP e comandos.
- Usuários e permissões: os cinco provedores não relacionais, Oracle, Firebird, SingleStore e as mudanças de MySQL e SQL Server.
- Construtores relacionais (objetos, sequências, modelos, DDL, catálogos).
- Na interface e no CI, por busca no diff: logs, TLS e redirecionamento, senha mantida na tela, área de transferência e arquivos; scripts de containers.

## Achados corrigidos

| Gravidade | Problema | Correção |
|---|---|---|
| Alta | Criar um usuário que já existia sobrescrevia senha e permissões no Redis (`ACL SETUSER reset`), no Couchbase (`PUT`) e, no CouchDB, a senha de um administrador do nó | O conector procura antes de gravar e recusa |
| Alta | Trocar a política de índices no Cosmos DB reenviava o container só com chave de partição, TTL e política: propriedades computadas, repositório analítico e configurações geoespaciais e de conflito se perdiam | O container volta inteiro como foi lido, com a política trocada |
| Média | Nome `.` ou `..` em usuário mudava o caminho da requisição HTTP (CouchDB, Couchbase); o banco de `_security` não era validado | Nomes recusados; o banco passa por `CouchDbNames.IsDatabase` |
| Média | Alterar container (remover coluna no Cassandra, ligar TTL no DynamoDB) não era marcado como destrutivo | `AlterContainer` é destrutivo |

A correção de "criar de novo" tem teste nos três servidores (rodam no CI, não nesta máquina).

## Observações sem mudança

- Um servidor pode citar parte de um comando com senha na mensagem de erro. A mensagem é escondida quando traz a senha inteira ou `PASSWORD`/`IDENTIFIED`, só aparece na tela de quem digitou e não vai para a auditoria.
- No CouchDB, o editor de documentos também grava documentos `_design/` (código no servidor), com a confirmação comum, sem o aviso que a árvore de objetos mostra.

## O que a revisão não cobre

- É revisão de código, sem teste de invasão nem servidores gerenciados reais.
- Não revisa o que já existia antes da Fase 14.
- As telas não foram abertas no aplicativo.
- No Db2 só a suíte de contrato rodou contra um servidor real (30/12/2026, container). Ela achou dois defeitos, corrigidos no mesmo PR: um cancelamento atrasado que interrompia o comando seguinte, e a sessão somente leitura que desfazia a escrita sem avisar.
