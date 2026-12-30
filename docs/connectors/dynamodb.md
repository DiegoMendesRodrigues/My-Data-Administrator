# Amazon DynamoDB (`dynamodb`)

Conector de família distribuída. O editor de comandos é somente leitura; itens, tabelas e índices globais são alterados por telas próprias ([ADR-MDA-102](../ADR/ADR-MDA-102-escrita-dynamodb.md)). Leitura: [ADR-MDA-037](../ADR/ADR-MDA-037-driver-dynamodb.md). Driver: `AWSSDK.DynamoDBv2` 4.1 (Apache 2.0).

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

- Um item por vez, em DynamoDB JSON (`{"id":{"S":"a"}}`), sempre confirmado e com condição: um valor alterado por outra pessoa não é gravado. A chave não muda; na janela o item aparece como "documento".
- Criar tabela (sob demanda por padrão; **pode gerar custo**), excluir, índice global, TTL e proteção contra exclusão. A tela espera a tabela ficar `ACTIVE`.
- Sem importação, transferência nem edição na grade. Nenhuma gravação é repetida.
- Os atributos além da chave vêm de uma amostra de 100 itens; as colunas de um resultado são as da primeira página com itens.
- Abrir dados pagina por deslocamento, lendo (e cobrando) os itens ignorados; sem ordenação por coluna.
- Não verificado em conta AWS real: a integração roda contra o DynamoDB Local no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).

## Usuários e permissões (ADR-MDA-104)

- Não suportado: o acesso é pelo IAM.
