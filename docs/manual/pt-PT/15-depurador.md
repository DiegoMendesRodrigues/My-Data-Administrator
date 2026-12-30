# Depurador PL/pgSQL {#depurador}

No PostgreSQL, executa uma função ou um procedimento PL/pgSQL passo a passo. Tudo decorre numa transação anulada no final, a menos que escolha manter.

## Iniciar {#iniciar-depuracao}

1. No explorador, clique com o botão direito na função e escolha **Depurar...**.
2. Preencha os argumentos (ou **Utilizar a predefinição**).
3. Escolha **Iniciar passo a passo** ou **Iniciar até ao ponto de paragem**.

## Controlar a execução {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Continuar** ({key:debugContinue}): até ao ponto de paragem seguinte
- **Avançar** ({key:debugStep}): uma instrução
- **Parar e anular** ({key:debugStop})
- **Pausar**: interrompe uma execução demorada

Marque pontos de paragem nas linhas. O painel **Variáveis** mostra os valores atuais e **Resultado** o que a rotina devolve. No final, pare para anular ou utilize **Manter alterações**, que pede confirmação.

## Limites {#limites-depuracao}

- Enquanto está parada, a depuração mantém bloqueios.
- Não entra nas rotinas chamadas.
- Não depura rotinas `SECURITY DEFINER`, com `COMMIT` ou `ROLLBACK`, funções de trigger, outras linguagens ou réplicas.
- É necessário o privilégio `TEMP`. Sem a extensão `pldebugger` e um superutilizador, é executada uma cópia temporária da rotina.
- As ações externas (como sequências) podem não ser anuladas; o ecrã avisa quando deteta.
- Em produção pede confirmação; as ligações só de leitura não depuram.
