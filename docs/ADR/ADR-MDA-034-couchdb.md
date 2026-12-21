# ADR-MDA-034 — Conector CouchDB (HTTP, sem pacote), somente leitura

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.4 (CouchDB P3), RF-MDA-001 a 007, RF-MDA-030, RNF-MDA-014; padrão dos ADR-MDA-023 e 024 |

## Contexto

O CouchDB fala HTTP e JSON. Os NoSQL novos da Fase 6 são somente leitura, com um envelope JSON validado e um dialeto que só classifica leituras como leitura.

## Decisão

1. **Sem pacote de driver.** `HttpClient` e `System.Text.Json` bastam para o que o conector faz (GET e a consulta Mango `POST /{db}/_find`, que só lê). Nenhuma dependência nova.
2. **Endereço.** `host[:porta]` (padrão 5984), nunca URL nem usuário e senha; o esquema é `https` quando o perfil exige TLS, com o certificado validado pelo sistema. Autenticação Basic com a senha do cofre. A senha é conferida em `/_session`, porque `/` responde sem credenciais.
3. **Modelo.** Cada banco do CouchDB aparece como uma "tabela" de documentos (`table/<banco>`); campos vêm de uma amostra de 100 documentos e os índices de `/{db}/_index`. Bancos de sistema (`_users`, `_replicator`) ficam de fora. Sem administrador, o `_all_dbs` é restrito: o campo banco do perfil nomeia o banco a listar.
4. **Comando.** O mesmo envelope `DocumentCommand` do MongoDB (`find` e `countDocuments`, com `filter`, `projection`, `sort`, `skip` e `limit`), traduzido para Mango (`selector`, `fields`, `sort` como lista, `skip`, `limit`). `countDocuments` sem filtro usa `doc_count`; com filtro, conta os ids em páginas de 1.000 até 100.000. O dialeto `couchdb` do SQL Engine é o do MongoDB (só o envelope válido é leitura). Ordenar exige índice Mango no campo, e o servidor avisa quando falta.
5. **Somente leitura.** Nada além de GET e `_find` existe no conector; capacidades de escrita Não suportadas. Sem exportação nem transferência.
6. **Testes.** Integração contra o CouchDB 3.4 por `MDA_TEST_COUCHDB=host:porta;usuario;senha` (container no job Ubuntu do CI).

## Consequências

- A matriz de capacidades ganha o conector `couchdb`.
