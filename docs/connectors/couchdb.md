# CouchDB (`couchdb`)

Conector de documentos. O editor de comandos é somente leitura; documentos, bancos, índices e design documents são alterados por telas próprias ([ADR-MDA-099](../ADR/ADR-MDA-099-escrita-couchdb.md)). Leitura: [ADR-MDA-034](../ADR/ADR-MDA-034-couchdb.md). Sem pacote de driver (HTTP e JSON).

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

- Edição de um documento por vez, sempre confirmada; o `_rev` recusa documento alterado por outra pessoa. `_id` não muda, anexos e `_security` não são editados.
- Criar e excluir banco, índices Mango (JSON) e design documents escritos como JSON, com aviso de que o código roda no servidor. Perfil que nomeia um banco lista só esse banco.
- Sem importação, transferência nem edição na grade. Nenhuma gravação é repetida; queda durante o envio é informada como resultado desconhecido.
- Campos inferidos de uma amostra de 100 documentos; valores aninhados aparecem como JSON.
- A contagem com filtro olha até 100.000 documentos.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).

## Usuários e permissões (ADR-MDA-104)

- Documentos de `_users`, administradores do nó e `_security` (MEMBER e ADMIN por banco). Um papel é só um nome: aparece quando um usuário ou um banco o tem, e não é criado aqui. O último membro de um banco não é removido, para não abrir o banco a todos. Um nó novo não tem o banco `_users`; crie-o no servidor (`PUT /_users`) antes de criar usuários.
