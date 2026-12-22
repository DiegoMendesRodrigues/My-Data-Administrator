# ADR-MDA-051: provedores de IA em nuvem por HTTP

- **Status:** Aprovado (Sprint 54; aprovação delegada pelo responsável em 22/12/2026)
- **Requisitos:** RF-MDA-062, RF-MDA-063

## Decisão

1. Só Anthropic (`/v1/messages`) e OpenAI (`/v1/chat/completions`), por `HttpClient`, sem SDK. Google fica de fora.
2. O endereço é fixo (`api.anthropic.com`, `api.openai.com`) e calculado pelo tipo na hora do uso, nunca lido do banco local; TLS padrão, sem redirecionamento, proxy do sistema permitido.
3. A chave fica só no cofre; sem chave, erro `ai.key_missing` (`Dependency`), sem alternativa em arquivo. O redator de logs mascara `sk-…` e `x-api-key`.
4. Erros nunca repetem o corpo da resposta. Recusa do modelo e resposta cortada são erros, não respostas.
5. Freio de 20 requisições por minuto por provedor, sem tentativa automática.
6. Custo: estimativa pelo tamanho do texto (≈ 4 caracteres por token) e preços embarcados, com a data da coleta. Só os modelos conferidos na tabela do provedor têm preço (hoje, os da Anthropic); os outros não mostram custo.

## Consequências

- Os preços envelhecem; a tela diz que são estimativa e de quando são.
