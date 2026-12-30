# Segurança: confirmações, somente leitura, auditoria e histórico {#seguranca}

O aplicativo ajuda a evitar acidentes. A autorização final é sempre do banco: para produção, use um usuário com o mínimo de permissões.

## Confirmações {#confirmacoes}

Antes de rodar, o aplicativo analisa o comando:

- `DROP`, `TRUNCATE`, `DELETE` ou `UPDATE` sem `WHERE` e `ALTER ... DROP` pedem confirmação em qualquer ambiente.
- Em conexões de **Produção**, também pedem confirmação os comandos que alteram dados ou estrutura, os administrativos e os que não puderam ser classificados.
- Leituras passam direto.

```sql
DELETE FROM itens_pedido;
```

![O pedido de confirmação](shot:confirmation)

Aparece um aviso no alto da aba. Clique em **Executar mesmo assim** ou em **Cancelar**. A confirmação vale uma vez, por pouco tempo e só para aquele texto; se cancelar, nada é enviado ao servidor.

## Somente leitura {#somente-leitura}

Marque **Somente leitura** na aba **Avançado** da conexão. O aplicativo bloqueia tudo o que não for leitura, e cada banco aplica também a sua própria proteção. No ODBC, a proteção é só a análise do comando.

## Auditoria {#auditoria}
<!-- covers: pageAudit -->

**Ferramentas** › **Auditoria** registra o que alterou, ou tentou alterar, os bancos: operações, bloqueios e confirmações. Leituras não entram. O texto SQL e os valores nunca são guardados, apenas um código de conferência.

![A página de auditoria](shot:audit)

Filtre por conexão e por resultado. A lista traz **Data e hora**, **Conexão**, **Operação**, **Onde**, **Resultado** e **Detalhes**, com 50 registros por página (**Anterior** e **Próxima**).

Em **Registro de auditoria** você liga ou desliga **Registrar eventos de auditoria** e define os **Dias de retenção** e o **Máximo de eventos** (padrão: ligada, 7 dias, 1.500). Há também o botão para limpar, com confirmação.

## Histórico de comandos {#historico}
<!-- covers: pageHistory -->

**Ferramentas** › **Histórico** mostra o que você executou, com sucesso, falha, cancelamento ou bloqueio.

![O histórico de comandos](shot:history)

- Filtre por **Conexão**.
- **Abrir no editor** acrescenta o texto ao editor de uma sessão aberta da conexão, sem executar.
- **Excluir** apaga uma entrada; **Limpar histórico** apaga tudo, com confirmação.

Em **Configuração do histórico**, escolha o **Modo**:

- **Texto completo** (padrão): grava o texto, exceto o que parece conter senhas.
- **Somente metadados**: grava data, duração, resultado e um código do comando.
- **Desligado**: não grava nada, e os rascunhos do editor não são salvos.

Defina também os **Dias de retenção** e o **Máximo de entradas** (padrão: 90 dias e 10.000) e clique em **Salvar configuração**. Textos muito longos são cortados. O histórico fica só no seu computador.
