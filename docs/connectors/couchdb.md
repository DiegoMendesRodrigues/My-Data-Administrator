# CouchDB (`couchdb`)

Conector de documentos **somente leitura**. Decisão: [ADR-MDA-034](../ADR/ADR-MDA-034-couchdb.md). Sem pacote de driver (HTTP e JSON).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 5984). Nunca URL, usuário ou senha. |
| Banco/catálogo | Opcional: nome do banco a mostrar. Sem ele, lista todos os bancos (exige permissão de administrador para `_all_dbs`). |
| Autenticação | Nenhuma ou usuário e senha (Basic, senha no cofre). |
| TLS | Quando exigido, `https` com validação do certificado. |

## Comandos

JSON, o mesmo envelope do MongoDB: `{"find":"banco","filter":{"qty":{"$gte":7}},"sort":{"qty":-1},"skip":0,"limit":100}` e `{"countDocuments":"banco","filter":{}}`. O filtro é um seletor Mango (sem `$options` no `$regex`: use `(?i)` no padrão). Ordenar exige um índice Mango no campo.

## Limitações

- Somente leitura; sem exportação, edição, importação, transferência ou administração.
- Campos inferidos de uma amostra de 100 documentos; valores aninhados aparecem como JSON.
- A contagem com filtro olha até 100.000 documentos.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).
