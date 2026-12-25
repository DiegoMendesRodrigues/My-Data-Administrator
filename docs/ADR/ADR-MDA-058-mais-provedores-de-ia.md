# ADR-MDA-058 — Mais provedores de IA remotos: DeepSeek, Gemini e Mistral

- **Status:** Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: nenhum provedor foi chamado; a conferência da retenção de dados e do uso em treinamento por fornecedor continua pendente.
- **Data:** 22/12/2026
- **Amplia:** [ADR-MDA-051](ADR-MDA-051-provedores-em-nuvem.md)

## Contexto

O responsável pelo produto pediu mais opções de IA além de Ollama, servidor local, Claude e OpenAI.

## Decisão

1. Três provedores remotos novos, pelo protocolo de chat da OpenAI, cada um com endereço fixo:
   DeepSeek (`https://api.deepseek.com/`), Gemini (`https://generativelanguage.googleapis.com/v1beta/openai/`) e
   Mistral (`https://api.mistral.ai/`). Endereços conferidos na documentação oficial em 22/12/2026.
2. Valem as regras já aprovadas: desligado por padrão, chave só no cofre, consentimento por provedor, prévia do texto
   antes do envio, valores literais mascarados, linhas de dados nunca saem e a IA só devolve texto.
3. `stream_options` vai para OpenAI, DeepSeek e Gemini; o Mistral não o documenta.
4. Sem tabela de preços para os novos: o custo estimado não aparece.

## Consequências e pendências

- São novos destinos para o texto que sai do computador. O responsável deve conferir a política de retenção e de uso
  para treinamento de cada fornecedor antes de aprovar.
- Nenhum deles foi chamado de verdade: não há chaves. A qualidade das respostas não foi verificada.
