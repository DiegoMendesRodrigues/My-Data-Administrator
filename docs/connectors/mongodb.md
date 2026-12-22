# MongoDB (`mongodb`)

Primeiro conector da família de documentos, **somente leitura**. Decisão: [ADR-MDA-023](../ADR/ADR-MDA-023-conectores-de-documentos-mongodb.md).

| Item | Comportamento |
|---|---|
| Driver | MongoDB.Driver 3.5 (oficial, Apache 2.0) |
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

## Limitações

- Sem escrita, exportação, importação, administração nem transações (capacidades `Não suportado`); `aggregate` fica para um ADR futuro.
- Os campos do explorador vêm de uma amostra: campos raros podem faltar.
- O filtro da grade compara `_id` como ObjectId só quando o texto tem 24 dígitos hexadecimais; em outras colunas o valor é texto.
- Cancelamento pelo token do driver; o limite de tempo do comando vai como `maxTimeMS`.
