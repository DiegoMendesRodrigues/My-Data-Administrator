# ADR-MDA-037 — Driver do conector DynamoDB (AWSSDK.DynamoDBv2), somente leitura

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.4 (DynamoDB P3), RF-MDA-001 a 007, RF-MDA-030, RNF-MDA-012, RNF-MDA-014; padrão dos ADR-MDA-023, 024, 034, 035 e 036 |

## Contexto

O DynamoDB não é relacional: o contrato é a chave (partição e ordenação), e o texto de consulta é o PartiQL (`ExecuteStatement`), que tem `SELECT` com `WHERE`, mas não tem `JOIN`, `OFFSET` nem `LIMIT`. Os NoSQL novos da Fase 6 são somente leitura (EFT §3.2: operações próprias, sem simular o relacional).

## Decisão

1. **Driver: `AWSSDK.DynamoDBv2` 4.1.100.1** (Apache 2.0, gerenciado; o mesmo `AWSSDK.Core` dos conectores de nuvem da Sprint 36). Nada nativo.
2. **Endereço.** Nome da região da AWS (`sa-east-1`) ou `host[:porta]` do DynamoDB Local (HTTP, porta 8000; a região vem da opção `region`, padrão `us-east-1`). Nunca esquema, usuário ou senha no endereço.
3. **Credenciais.** Usuário = ID da chave de acesso e senha = chave secreta (a senha fica no cofre; nada é gravado ou registrado pelo conector). Com os dois vazios, o SDK usa as credenciais do ambiente (variáveis, perfil, função). O DynamoDB Local aceita qualquer chave. O teste da conexão lista uma tabela.
4. **Somente leitura.** Uma só instrução `SELECT` de PartiQL: `SingleReadGuard` recusa o resto antes de o texto sair do processo; as permissões do usuário IAM são a autoridade final. Dialeto `ansi` no SQL Engine. Capacidades de escrita Não suportadas.
5. **Custo.** Um `SELECT` sem a chave de partição é um *scan*: lê (e cobra) a tabela inteira. O conector não impede isso (o usuário pode querer), mas a documentação avisa, o resultado interativo para em 10.001 linhas e o tempo limite da instrução vale.
6. **Metadados.** Tabelas (`ListTables`), atributos de chave (`DescribeTable`, com o tipo) e os demais atributos inferidos de uma amostra de 100 itens (Parcial), índices secundários globais e locais. Nenhum atributo é informado como chave de linha: abrir dados pagina por deslocamento.
7. **Abrir dados.** `SELECT * FROM "t" [WHERE …]` com valores em parâmetros posicionais `?`; sem `OFFSET`, o executor ignora as primeiras linhas (parâmetro reservado `mda_skip`) e para depois da página mais uma (`mda_take`), com `Limit` igual à soma para não ler a tabela toda. Sem ordenação (o DynamoDB só ordena pela chave de ordenação de uma consulta por chave).
8. **Valores.** `S` texto, `N` `decimal` (texto se não couber), `BOOL`, `B` em hexadecimal; conjuntos, listas e mapas como JSON. As colunas são as da primeira página que traz itens; atributos que só aparecem depois ficam fora.
9. **Cancelamento** pelo token do SDK.
10. **Testes.** Integração contra o DynamoDB Local (`MDA_TEST_DYNAMODB=host:porta`) no job Ubuntu do CI.

## Consequências

- Um pacote novo (`AWSSDK.DynamoDBv2`) e a matriz de capacidades ganha o conector `dynamodb`. Contas AWS reais não são testadas.
