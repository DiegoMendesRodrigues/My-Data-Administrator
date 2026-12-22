# ADR-MDA-050: o SQL Assistant devolve texto

- **Status:** Aprovado (Sprint 53; aprovação delegada pelo responsável em 22/12/2026)
- **Requisitos:** RF-MDA-060, RF-MDA-061, CA-MDA-014

## Decisão

1. O painel do editor faz quatro pedidos: gerar, explicar, corrigir e formatar. Sempre nesta ordem: pedido, prévia do texto exato, autorização (provedor remoto), envio, resposta.
2. Mudar provedor, tarefa, nível, pedido ou tabelas descarta a prévia.
3. A resposta é texto. Blocos ```sql ganham um selo pela mesma análise do editor (classificador e analisador de risco): altera, remove ou não classificado.
4. "Inserir na aba" acrescenta o texto ao fim da aba ativa e nada mais; não acontece enquanto uma execução está em andamento. Executar continua sendo um ato do usuário, pelo fluxo normal, com confirmações e auditoria.
5. O painel conhece o editor só por `IAiEditorContext` (ler, inserir); um teste de arquitetura impede que dependa do workspace, que executa.
6. O histórico da conversa não é gravado nem sobrevive à sessão.
7. A resposta chega inteira (sem atualização em pedaços na tela), para os valores mascarados serem repostos antes de aparecer.
