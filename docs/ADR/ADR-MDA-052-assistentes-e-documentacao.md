# ADR-MDA-052: assistentes e documentação

- **Status:** Aprovado (Sprints 55 e 56; aprovação delegada pelo responsável em 22/12/2026)
- **Requisitos:** RF-MDA-060 a 064

## Decisão

1. Conselheiro de consulta, revisão de esquema, diagnóstico do servidor, descrição de tabelas e conversão entre dialetos são **tarefas** do mesmo painel: passam pela mesma prévia, autorização e auditoria, e devolvem só texto.
2. O diagnóstico envia **só números agregados** (quantas sessões por estado e por espera, maior duração, esperas por bloqueio, métricas, índices apontados pelo servidor). Nunca usuário, endereço, instrução em execução ou nome de objeto bloqueado. Para agir, o texto aponta para as telas do aplicativo.
3. O dicionário de dados é gerado do `SchemaSnapshot`, em Markdown ou HTML, **sem IA**, com os nomes escapados.
4. As descrições escritas pela IA são uma tarefa do painel, marcadas como sugeridas e não misturadas ao dicionário (simplificação em relação ao plano, que previa lotes dentro do dicionário).
5. Na conversão, o usuário escolhe o banco de destino; a resposta aparece ao lado do editor, o risco é avaliado pelo dialeto de destino e nada é aplicado.
