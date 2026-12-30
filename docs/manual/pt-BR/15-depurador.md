# Depurador PL/pgSQL {#depurador}

No PostgreSQL você executa uma função ou um procedimento PL/pgSQL passo a passo. Tudo roda numa transação desfeita ao terminar, a menos que você escolha manter.

## Iniciar {#iniciar-depuracao}

1. No explorador, clique com o botão direito na função e escolha **Depurar...**.
2. Preencha os argumentos (ou **Usar o padrão**).
3. Escolha **Iniciar passo a passo** ou **Iniciar até o ponto de parada**.

## Controlar a execução {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Continuar** ({key:debugContinue}): até o próximo ponto de parada
- **Avançar** ({key:debugStep}): uma instrução
- **Parar e desfazer** ({key:debugStop})
- **Pausar**: interrompe uma execução longa

Marque pontos de parada nas linhas. O painel **Variáveis** mostra os valores atuais e **Resultado** o que a rotina devolve. Ao terminar, pare para desfazer ou use **Manter alterações**, que pede confirmação.

## Limites {#limites-depuracao}

- Enquanto está parada, a depuração segura bloqueios.
- Não entra nas rotinas chamadas.
- Não depura rotinas `SECURITY DEFINER`, com `COMMIT` ou `ROLLBACK`, funções de gatilho, outras linguagens ou réplicas.
- É preciso o privilégio `TEMP`. Sem a extensão `pldebugger` e um superusuário, roda uma cópia temporária da rotina.
- Ações externas (como sequências) podem não ser desfeitas; a tela avisa quando percebe.
- Em produção pede confirmação; conexões somente leitura não depuram.
