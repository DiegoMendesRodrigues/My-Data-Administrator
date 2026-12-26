# Amazon DynamoDB (`dynamodb`)

Conector de família distribuída, **somente leitura**. Decisão: [ADR-MDA-037](../ADR/ADR-MDA-037-driver-dynamodb.md). Driver: `AWSSDK.DynamoDBv2` 4.1 (Apache 2.0).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | Região da AWS (`sa-east-1`) ou `host[:porta]` do DynamoDB Local (porta 8000). Nunca usuário ou senha. |
| Opção `region` | Região a usar com um endereço `host:porta` (padrão `us-east-1`). |
| Usuário e senha | ID da chave de acesso e chave secreta (a chave secreta fica no cofre). Vazios: credenciais do ambiente (variáveis, perfil, função). |

TLS: uma região usa sempre HTTPS. Com `host:porta`, `Exigir TLS` usa HTTPS, exceto em um endereço desta máquina (`localhost`), onde o DynamoDB Local só fala HTTP.

## Editor

Uma instrução PartiQL `SELECT` por execução (`SELECT * FROM "tabela" WHERE "id" = 1`); o resto é recusado antes de sair do processo. **Atenção ao custo:** um `SELECT` sem a chave de partição varre a tabela inteira e consome (e cobra) capacidade de leitura.

## Limitações

- Somente leitura; sem exportação, edição, importação, transferência ou administração.
- Os atributos além da chave vêm de uma amostra de 100 itens; as colunas de um resultado são as da primeira página com itens.
- Abrir dados pagina por deslocamento, lendo (e cobrando) os itens ignorados; sem ordenação por coluna.
- Não verificado em conta AWS real: a integração roda contra o DynamoDB Local no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).
