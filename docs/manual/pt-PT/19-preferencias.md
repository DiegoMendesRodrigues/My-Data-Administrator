# Preferências, atalhos e pasta de dados {#preferencias}

## Preferências {#janela-preferencias}
<!-- covers: preferences -->

**Ficheiro** › **Preferências** abre uma janela própria.

![A janela de preferências](shot:preferences)

- **Tema**: **Seguir o sistema**, **Claro** ou **Escuro**.
- **Idioma**: **Seguir o sistema**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** ou **Français**. Aplica-se ao reabrir.
- **Elementos visíveis**: painel, barras de ferramentas e barra de estado.
- **Pasta de dados** (veja abaixo).
- **Modelos de código...** abre a janela de modelos.
- **Chaves de servidores SSH de confiança**: lista as chaves; **Remover chave** permite confiar numa nova.

O tema, o idioma e a pasta só valem depois de **Guardar**. **Cancelar** descarta.

## Pasta de dados {#pasta-dados}

É onde ficam a base de dados local da aplicação, os registos e as cópias de segurança. A predefinição é `%LOCALAPPDATA%\MyDataAdministrator` no Windows e `~/.local/share/MyDataAdministrator` no Linux.

Ao escolher outra pasta, a base de dados local é copiada para ela na abertura seguinte; a antiga não é apagada. A nova pasta não pode ficar dentro da atual. Se já tiver uma base de dados da aplicação, será essa a utilizada (as suas ligações atuais não aparecem nela). Se a pasta não for encontrada na abertura, a aplicação não cria nada e oferece **Utilizar a pasta predefinida**. A variável de ambiente `MDA_DATA_DIR` tem prioridade sobre a escolha.

As palavras-passe não ficam nessa pasta: estão no cofre do sistema. Os registos não contêm palavras-passe.

## Encriptação da base de dados local {#banco-cifrado}

A base de dados local da aplicação (ligações, histórico, rascunhos e auditoria) é encriptada. A chave fica apenas no cofre de palavras-passe do sistema. Na primeira abertura desta versão, a base de dados existente é convertida. **Faça antes uma cópia da pasta de dados** se não quiser depender apenas da conversão. Sem cofre disponível, a base de dados fica sem encriptação e a barra de estado avisa. Se a chave se perder, a aplicação não apaga nada e permite começar uma base nova, guardando a antiga.

## Versões novas {#atualizacoes}
<!-- covers: checkUpdates -->

**Ajuda** › **Procurar atualizações** consulta a versão atual publicada no website do My Data Administrator e responde numa janela: **Atualizado**, quando já usa a versão atual, ou **Nova versão**, com o botão **Transferir a nova versão**, que abre o website. Nada é transferido nem instalado pela aplicação. Se a consulta falhar, o aviso aparece na barra de estado. A verificação automática, uma vez por dia, vem desligada e é ligada nas **Preferências**; só avisa na barra de estado.

## Atalhos de teclado {#atalhos}
<!-- covers: shortcuts -->

**Ajuda** › **Teclas de atalho** lista todas as funções, por área.

![A janela de teclas de atalho](shot:shortcuts)

- **Alterar**: prima a nova combinação (Esc cancela).
- **Remover**: retira o atalho.
- **Repor predefinições**: volta ao original.

São aceites as teclas F1 a F24 (sozinhas ou com Shift) e Ctrl ou Alt com outra tecla que o editor não utilize. Se a combinação já existir, a aplicação pergunta se a deve substituir. Os atalhos assinalados como **Fixo** pertencem ao editor, ao diagrama ou ao sistema. Várias funções não têm tecla predefinida; pode escolher uma. No Linux, o método de entrada (IBus) pode capturar algumas teclas, como a de gerar UUID.

## Limitações conhecidas {#limitacoes-conhecidas}

A acessibilidade do editor SQL com leitores de ecrã é limitada (não indica a linha, o caráter e a seleção). Várias funções não foram verificadas em todas as bases de dados e sistemas; teste numa base de dados descartável antes de utilizar em produção.
