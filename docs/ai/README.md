# Inteligência artificial

A IA vem **desligada**. Ela só devolve texto: não executa comandos (ADR-MDA-048 a 052 e 058).

## Provedores

| Provedor | Onde roda | Endereço | Chave | Custo estimado na prévia | Consentimento |
|---|---|---|---|---|---|
| Ollama | neste computador | loopback, editável (padrão `http://localhost:11434`) | opcional | não | não |
| Compatível com OpenAI (local) | neste computador | loopback, editável (padrão `http://localhost:1234`) | opcional | não | não |
| Anthropic | nuvem | `https://api.anthropic.com/`, fixo | obrigatória | sim, para os modelos do catálogo | sim |
| OpenAI | nuvem | `https://api.openai.com/`, fixo | obrigatória | não (preços não catalogados) | sim |
| DeepSeek | nuvem | `https://api.deepseek.com/`, fixo | obrigatória | não | sim |
| Gemini | nuvem | `https://generativelanguage.googleapis.com/v1beta/openai/`, fixo | obrigatória | não | sim |
| Mistral | nuvem | `https://api.mistral.ai/`, fixo | obrigatória | não | sim |

Modelos com preço no catálogo (coletado em 22/12/2026): `claude-fable-5-2`, `claude-opus-5-6`, `claude-sonnet-5-6`, `claude-haiku-5-5`. O nome do modelo é campo livre; "Testar" lista os que o servidor oferece. DeepSeek, Gemini e Mistral vêm do ADR-MDA-058 (aprovado) e nunca foram chamados de verdade.

Limites: 20 requisições por minuto por provedor, tempo limite de 5 minutos, resposta de até 2 milhões de caracteres.

## Tarefas e contexto

Todas passam pela prévia do texto exato. **Linhas de dados nunca são enviadas.**

| Tarefa | O que pode ir |
|---|---|
| Gerar, explicar, corrigir, formatar | o pedido; conforme o nível: estrutura das tabelas, instrução e plano |
| Aconselhar a consulta | o mesmo, mais os índices que o servidor aponta |
| Revisar o esquema, descrever tabelas | estrutura das tabelas escolhidas |
| Converter para outro banco | instrução (e estrutura, se escolhida) e o dialeto de destino |
| Diagnosticar o servidor | só números: sessões por estado e espera, bloqueios, métricas e índices apontados |

Níveis: só o que você escrever; estrutura; estrutura e instrução; estrutura, instrução e plano (`EXPLAIN`, nunca executa).

## Proteções

- Valores, comentários e expressões viram marcadores `[[vN]]`; nomes viram `[[nN]]` se a opção estiver ligada.
- Instrução que possa conter senha ou chave não é enviada.
- Conteúdo do banco vai em blocos de dados, e o modelo é instruído a não obedecer ao que estiver neles. Isso **não é garantia**: por isso nada é executado e o SQL sugerido recebe selo de risco.
- Auditoria `ai.send` sem texto, resposta ou nomes. O histórico da conversa não é gravado.
- O que **você digita** no pedido vai como está; confira a prévia.
