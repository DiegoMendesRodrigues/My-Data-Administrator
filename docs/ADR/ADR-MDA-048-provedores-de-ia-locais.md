# ADR-MDA-048: porta de IA, provedores locais e adesão

- **Status:** Aprovado (Sprint 51; aprovação delegada pelo responsável em 22/12/2026)
- **Requisitos:** RF-MDA-062 a 064, CA-MDA-014, EAS §13.3

## Decisão

1. A porta `IAiProvider` só troca texto: lista modelos e completa uma conversa, com a resposta entregue em pedaços a um `IAiTextSink`. Os adaptadores ficam em `Engines/Ai`, por `HttpClient` e `System.Text.Json`, sem SDK.
2. A IA vem **desligada** (`ai.enabled` = falso). Com ela desligada nada é chamado.
3. Provedores locais desta sprint: Ollama (`/api/tags`, `/api/chat`) e servidor compatível com OpenAI (`/v1/models`, `/v1/chat/completions`).
4. **Local significa este computador** (`localhost`, `127.0.0.0/8`, `::1`). O endereço é validado ao salvar e de novo na conexão: o `ConnectCallback` resolve o nome e recusa qualquer IP fora do loopback (vence o arquivo hosts e o DNS rebinding); sem proxy e sem redirecionamento. Um Ollama em outra máquina da rede não é aceito nesta fase.
5. A chave de API fica no cofre do sistema (`ISecretStore`); a tabela `ai_providers` guarda só a referência. Mudar o tipo ou o endereço descarta a chave, para que a chave de um servidor nunca vá a outro.
6. Erros do servidor viram códigos próprios, sem repetir o corpo da resposta, que pode ecoar o que foi enviado. Resposta interrompida é erro, não resposta parcial.
7. Um teste de arquitetura (`AiRuleTests`) impede o código de IA de referenciar executores, linhas, sessões ou perfis.

## Consequências

- Sem pacote novo.
- O endereço nunca leva usuário, senha, consulta ou fragmento.
