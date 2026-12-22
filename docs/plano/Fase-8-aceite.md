# Fase 8: aceite manual

**Estado:** a fase está encerrada no código; este aceite **não foi executado**. Os testes usam servidores falsos: nenhum provedor real (Ollama, Anthropic, OpenAI) foi chamado.

## Preparação

1. Rode o aplicativo com `MDA_DATA_DIR` apontando para uma pasta descartável.
2. Para o caminho local, instale o Ollama e um modelo pequeno. Para a nuvem, use uma chave de teste com limite de gasto.

## Roteiro

| # | Passo | Esperado |
|---|---|---|
| 1 | Abrir o aplicativo pela primeira vez | IA desligada; o assistente diz para ligar |
| 2 | Página IA: ligar, cadastrar Ollama, Testar | Lista os modelos instalados |
| 3 | Cadastrar endereço de outra máquina como provedor local | Recusado |
| 4 | Assistente: explicar uma consulta com texto e número; ver a prévia | Valores viram `[[v1]]`; nenhuma linha de dados; o destino aparece |
| 5 | Mudar o pedido depois da prévia | A prévia some e Enviar desabilita |
| 6 | Cadastrar Anthropic ou OpenAI sem chave e enviar | Erro pedindo a chave |
| 7 | Com chave: primeira prévia | Pede autorização e mostra custo estimado (Anthropic) |
| 8 | Pedir um `DELETE` sem `WHERE`, inserir na aba | Selo de perigo; só o texto entra; executar pede confirmação |
| 9 | Cancelar durante a espera | Volta sem resposta; nada quebra |
| 10 | Diagnosticar o servidor e ler a prévia | Só números: sem usuário, endereço ou SQL |
| 11 | Converter uma consulta para outro banco | Resposta ao lado; nada aplicado |
| 12 | Modelo: salvar o dicionário em Markdown e HTML, abrir os dois | Tabelas legíveis; nomes com `|` ou `<` corretos |
| 13 | Ligar "mascarar nomes" e repetir o passo 4 | Nomes viram `[[n1]]`; a resposta os repõe |
| 14 | Desligar a IA, religar e preparar um envio remoto | Pede autorização de novo |
| 15 | Ver os logs em `<dados>/logs` e a tela de auditoria | Sem chave, pedido, resposta ou nomes; `ai.send` com hash |
| 16 | Teclado e leitor de tela no painel e na página IA | Tudo alcançável e anunciado |
| 17 | Avaliar a qualidade das respostas com um modelo local pequeno | Registrar o resultado |

## Limitações conhecidas

- Data Quality e Modeling Assistant não foram feitos.
- Descrições da IA não entram no arquivo do dicionário.
- A resposta não aparece aos poucos.
- Preços só para os modelos da Anthropic, com data de coleta.
- Um nome de tabela ou coluna que contenha uma instrução vai na prévia (é um nome); ligue o mascaramento de nomes se isso importar.
