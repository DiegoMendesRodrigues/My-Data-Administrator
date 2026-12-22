# ADR-MDA-049: Context Broker, mascaramento, prévia e consentimento

- **Status:** Aprovado (Sprint 52; aprovação delegada pelo responsável em 22/12/2026)
- **Requisitos:** RF-MDA-062 a 064, CA-MDA-014

## Decisão

1. O único caminho até um servidor de IA é `IAiAssistantUseCases`: `PrepareAsync` devolve o texto exato que seria enviado e um token; `SendAsync` recebe o mesmo texto e o token, ligado ao SHA-256 do provedor, endereço, modelo e mensagens. Mudou algo, a prévia precisa ser refeita.
2. Níveis: nada, estrutura, estrutura e instrução, estrutura, instrução e plano (`EXPLAIN`, nunca executa). **Linhas de dados nunca entram**: o broker só usa os casos de uso de leitura de esquema e de plano.
3. Valores, comentários e expressões (`CHECK`, padrões) viram marcadores `[[vN]]`; nomes viram `[[nN]]` se a opção estiver ligada. O mapa fica só em memória e serve para repor os valores na resposta. Texto que o lexer não lê com certeza (aspa ou comentário abertos, barra invertida ambígua) não é enviado; instrução que possa ter senha também não.
4. Em planos, textos entre aspas e números viram `?`, salvo `cost=`, `rows=` e `width=`.
5. O contexto vai em blocos `<data>`, com o fechamento neutralizado, e a instrução do sistema manda não obedecer ao que estiver dentro. Tabelas que não cabem no limite saem inteiras, com aviso.
6. Provedor remoto exige consentimento com data, ligado ao endereço; desligar a IA apaga os consentimentos.
7. Auditoria `ai.send`: provedor, modelo, nível, tamanho, quantidade mascarada e hash; nunca o texto, a resposta ou nomes.
8. O broker injeta casos de uso de leitura (padrão novo, restrito pelo `AiRuleTests`).

## Consequências

- O histórico de conversa não é gravado.
- O mascaramento reduz o risco, mas não o elimina: o que o usuário digita no pedido vai como está, e por isso a prévia é obrigatória.
