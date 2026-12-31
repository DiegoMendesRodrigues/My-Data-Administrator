# MongoDB (`mongodb`)

Primeiro conector da família de documentos. O editor e a grade são **somente leitura**; um documento por vez pode ser alterado pela janela própria ([ADR-MDA-080](../ADR/ADR-MDA-080-edicao-mongodb.md)). Decisão: [ADR-MDA-023](../ADR/ADR-MDA-023-conectores-de-documentos-mongodb.md).

| Item | Comportamento |
|---|---|
| Driver | MongoDB.Driver 3.14 (oficial, Apache 2.0); exige servidor MongoDB 4.4 ou mais novo |
| Endereço | `host[:porta][,host2...]` (porta padrão 27017) ou `mongodb://` / `mongodb+srv://` **sem usuário nem senha**: o usuário vai no campo próprio e a senha só no cofre do sistema (`mongodb.credentials_in_endpoint`) |
| Autenticação | `None` ou `UsernamePassword` (banco de autenticação: `authSource` do endereço, senão `admin`) |
| TLS | `Exigir TLS` liga o TLS com certificado validado; uma opção do endereço (`tlsInsecure=true`) não enfraquece isso. Sem ela, vale o que o endereço pedir (`tls=true`, `mongodb+srv`) |
| Banco | O campo "banco" do perfil limita o explorador a ele; vazio lista todos os bancos |
| Explorador | Bancos → coleções e views → campos (inferidos de 100 documentos) e índices |
| Dados | "Abrir dados" pagina por deslocamento, ordenado por `_id` (ou pela coluna escolhida); valores aninhados aparecem como JSON |

## Consultas

O editor aceita **um comando JSON de leitura** (não é SQL). O Security Engine só o reconhece como leitura se for exatamente este formato:

```json
{"find":"pedidos","database":"loja","filter":{"total":{"$gt":100}},"projection":{"total":1},"sort":{"total":-1},"skip":0,"limit":100}
{"countDocuments":"pedidos","filter":{"status":"aberto"}}
```

- `database` é opcional (padrão: o banco do perfil); `limit` vai de 1 a 10.001 (padrão 1.000).
- Recusados em qualquer posição: `$where`, `$function`, `$accumulator`, `$out`, `$merge`, e qualquer outro comando (`insert`, `update`, `delete`, `drop`, `aggregate`...).
- Os campos de topo dos documentos viram colunas; um campo com tipos diferentes vira texto.

## Edição de um documento (`data.document_edit`, parcial)

- Menu da célula: editar, novo, duplicar e excluir; menu da coleção: novo documento. Só em perfil que não é somente leitura, sempre com confirmação.
- O texto é Extended JSON canônico, lido do servidor pelo `_id` (nunca da grade); a alteração envia só `$set`/`$unset` dos campos de topo alterados, filtrados pelo `_id` e pelos valores e tipos lidos. Documento mudado: conflito, nada é gravado.
- Somente leitura: views, séries temporais e documentos acima de 1 MiB (estes podem ser excluídos). O `_id` não muda; campo com ponto ou começando com `$` não é alterado; só a ordem dos campos não é gravada.
- Sem resposta do servidor, o resultado é desconhecido e nada é reenviado (retryable writes desligado).
- Não verificado em servidor: coleções com collation, coleções fragmentadas e tipos diferentes dentro de arrays e subdocumentos (a comparação do filtro é numérica ali).
- FerretDB não oferece edição (não testado).

## Criar e excluir coleção

- Menu do banco ou da pasta de tabelas: **Nova coleção...**; menu da coleção: **Excluir coleção...**.

## Bancos, coleções, índices, views e validadores (`data.container_admin` e `data.index_admin`, parciais)

- Pelo menu da árvore: novo banco (com a primeira coleção) e excluir banco; nova coleção, renomear (nunca sobre outra) e excluir; novo índice e excluir índice; nova view e editar view; validador ([ADR-MDA-096](../ADR/ADR-MDA-096-contrato-de-escrita-nao-relacional.md), [ADR-MDA-097](../ADR/ADR-MDA-097-edicao-mongodb-e-ferretdb-v2.md)).
- Toda ação mostra o comando, é confirmada, é enviada uma única vez, é bloqueada em perfil somente leitura e auditada sem texto.
- Definições em JSON com chaves de uma lista fechada; `$out`, `$merge`, `$function`, `$accumulator` e `$where` são recusados. `admin`, `local`, `config`, coleções `system.` e o índice `_id_` não mudam.
- Para alterar um índice, exclua e crie de novo.
- Cria só coleção comum e vazia; não exclui views nem coleções `system.`, e nada nos bancos `admin`, `local` e `config`.

## Limitações

- Sem exportação, importação, administração nem transações (capacidades `Não suportado`); `aggregate` fica para um ADR futuro.
- Os campos do explorador vêm de uma amostra: campos raros podem faltar.
- O filtro da grade compara `_id` como ObjectId só quando o texto tem 24 dígitos hexadecimais; em outras colunas o valor é texto.
- Cancelamento pelo token do driver; o limite de tempo do comando vai como `maxTimeMS`.

## Ferramentas de dados (Fase 11)

- **Busca** (ADR-MDA-074): coleções, campos amostrados, views e índices; nos dados, expressão regular só nos campos de uma amostra, o que pode omitir achados. Nunca executada contra um servidor.
- **Agrupamento e gráficos:** só sobre as linhas carregadas.
- **Mapa:** documentos GeoJSON.
- **Backup** (ADR-MDA-059): `mongodump`; o FerretDB não tem.

## Usuários e permissões (ADR-MDA-104)

- Por `createUser`, `updateUser`, `dropUser`, `createRole` e papéis; o nome é `banco.usuario`. Privilégios chegam pelos papéis. No Atlas o servidor recusa: os usuários são geridos no painel.
