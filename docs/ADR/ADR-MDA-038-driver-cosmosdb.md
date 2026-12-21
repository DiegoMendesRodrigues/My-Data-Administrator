# ADR-MDA-038 — Driver do conector Cosmos DB (Microsoft.Azure.Cosmos, API NoSQL, modo Gateway), somente leitura

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.4 (Cosmos DB P3), RF-MDA-001 a 007, RF-MDA-030, RNF-MDA-012, RNF-MDA-014; padrão dos ADR-MDA-023, 024, 034 a 037 |

## Contexto

O plano da Fase 6 pede `Microsoft.Azure.Cosmos` (MIT) só para a API NoSQL (as APIs Gremlin, Table, PostgreSQL e Cassandra do Cosmos ficam fora), e o ADR deve provar o modo Gateway sem DLL nativa no Linux.

## Decisão

1. **Driver: `Microsoft.Azure.Cosmos` 3.65.0** (MIT). A biblioteca nativa de plano de consulta (`ServiceInterop`) só entra no modo direto no Windows; o cliente é **sempre criado em `ConnectionMode.Gateway` com `LimitToEndpoint`**, que é HTTPS puro, sem componente nativo, igual no Windows e no Linux. A prova que o repositório carrega: um teste de unidade cria o cliente nesse modo e roda no job Ubuntu e no Windows do CI; o modo direto nunca é ligado. Contas reais e o emulador não foram verificados nesta etapa.
2. **Endereço.** `host[:porta]` da conta (`minhaconta.documents.azure.com`; `localhost:8081` para o emulador), sempre HTTPS com o certificado validado; nunca esquema, usuário ou chave. A opção `insecure_tls=true` (só aceita para `localhost`) confia no certificado autoassinado do emulador. Senha = chave da conta (no cofre). O campo banco é o database (obrigatório para consultar; opcional para só listar).
3. **Autenticação.** Somente a chave da conta (`UsernamePassword`, com o usuário ignorado). Entra ID para o Cosmos fica para uma evolução (RBAC de dados) e novo ADR.
4. **Somente leitura.** Uma só instrução `SELECT` (`SingleReadGuard`); a API de consulta do Cosmos nem sequer escreve, e a chave de conta continua sendo a autoridade (use uma chave somente leitura). Dialeto `ansi` no SQL Engine.
5. **Container.** Uma consulta do Cosmos pertence a um container: é o identificador depois de `FROM` (`SELECT * FROM items i WHERE i.qty > 5`, que a API aceita como nome do container); a página de uma tabela leva o container no parâmetro reservado `mda_container`.
6. **Metadados.** Databases, containers (com a chave de partição), campos inferidos de uma amostra de 100 itens (Parcial; as propriedades de sistema `_rid`, `_self`, `_etag`, `_attachments` e `_ts` ficam escondidas) e os caminhos das políticas de índice. Nenhum campo é chave de linha: abrir dados pagina por `OFFSET`/`LIMIT`.
7. **Abrir dados.** `SELECT c["a"], … FROM c WHERE … ORDER BY … OFFSET n LIMIT m`, com valores como parâmetros nomeados e propriedades como `c["nome"]`. Filtros por igualdade, comparação, `CONTAINS` e `STARTSWITH` (sem diferenciar maiúsculas). A ordenação exige índice na propriedade (o serviço avisa).
8. **Valores.** O resultado é lido pelo iterador de fluxo (JSON); objetos e vetores viram texto JSON, `SELECT VALUE` vira uma coluna `value`.
9. **Cancelamento** pelo token do SDK; o limite de tempo da instrução vale.
10. **Testes.** Unidade (endereço, container, página, criação do cliente) em todo CI. A integração roda contra o emulador ou uma conta de teste só quando `MDA_TEST_COSMOSDB=host:porta;chave` existe (sem a variável é ignorada): o emulador em Linux é pesado e instável demais para o job comum.

## Consequências

- Um pacote novo (`Microsoft.Azure.Cosmos`, com `Newtonsoft.Json` e `Azure.Core` transitivos) e a matriz de capacidades ganha o conector `cosmosdb`.
