# Azure Cosmos DB, API NoSQL (`cosmosdb`)

Conector de documentos, **somente leitura**. Decisão: [ADR-MDA-038](../ADR/ADR-MDA-038-driver-cosmosdb.md). Driver: `Microsoft.Azure.Cosmos` 3.65 (MIT), em modo Gateway (HTTPS, sem componente nativo).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host[:porta]` da conta (`minhaconta.documents.azure.com`; `localhost:8081` no emulador). Sempre HTTPS; nunca esquema, usuário ou chave. |
| Banco | Database (obrigatório para consultar). |
| Senha | Chave da conta (no cofre); prefira uma chave somente leitura. |
| Opção `insecure_tls` | `true` só para `localhost`: confia no certificado autoassinado do emulador. |

## Editor

Uma instrução `SELECT` da API NoSQL por execução. O container é o identificador depois de `FROM`: `SELECT i.name, i.qty FROM items i WHERE i.qty >= @q`. `SELECT VALUE …` devolve uma coluna `value`. Consultas entre partições custam mais unidades de requisição (RU).

## Limitações

- Somente API NoSQL, somente leitura; sem exportação, edição, importação, transferência ou administração. Entra ID (RBAC de dados) ainda não é suportado.
- Os campos de um container vêm de uma amostra de 100 itens; as propriedades de sistema ficam escondidas.
- Abrir dados pagina por `OFFSET`/`LIMIT`; ordenar exige índice na propriedade.
- Não verificado em conta real nem no emulador: a integração só roda com `MDA_TEST_COSMOSDB`.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).
