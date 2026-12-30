# Segurança: confirmações, só de leitura, auditoria e histórico {#seguranca}

A aplicação ajuda a evitar acidentes. A autorização final é sempre da base de dados: em produção, utilize um utilizador com o mínimo de permissões.

## Confirmações {#confirmacoes}

Antes de executar, a aplicação analisa o comando:

- `DROP`, `TRUNCATE`, `DELETE` ou `UPDATE` sem `WHERE` e `ALTER ... DROP` pedem confirmação em qualquer ambiente.
- Em ligações de **Produção**, também pedem confirmação os comandos que alteram dados ou estrutura, os administrativos e os que não puderam ser classificados.
- As leituras passam diretamente.

```sql
DELETE FROM linhas_encomenda;
```

![O pedido de confirmação](shot:confirmation)

Aparece um aviso no topo do separador. Clique em **Executar mesmo assim** ou em **Cancelar**. A confirmação vale uma única vez, por pouco tempo e apenas para aquele texto; se cancelar, nada é enviado ao servidor.

## Só de leitura {#somente-leitura}

Marque **Só de leitura** no separador **Avançado** da ligação. A aplicação bloqueia tudo o que não seja leitura, e cada base de dados aplica também a sua própria proteção. No ODBC, a proteção é apenas a análise do comando.

## Auditoria {#auditoria}
<!-- covers: pageAudit -->

**Ferramentas** › **Auditoria** regista o que alterou, ou tentou alterar, as bases de dados: operações, bloqueios e confirmações. As leituras não entram. O texto SQL e os valores nunca são guardados, apenas um código de verificação.

![A página de auditoria](shot:audit)

Filtre por ligação e por resultado. A lista apresenta **Data e hora**, **Ligação**, **Operação**, **Destino**, **Resultado** e **Detalhes**, com 50 registos por página (**Anterior** e **Seguinte**).

Em **Registo de auditoria** ativa ou desativa **Registar eventos de auditoria** e define os **Dias de retenção** e o **Máximo de eventos** (predefinição: ativada, 7 dias, 1.500). Há também o botão para limpar, com confirmação.

## Histórico de comandos {#historico}
<!-- covers: pageHistory -->

**Ferramentas** › **Histórico** mostra o que executou, com sucesso, falha, cancelamento ou bloqueio.

![O histórico de comandos](shot:history)

- Filtre por **Ligação**.
- **Abrir no editor** acrescenta o texto ao editor de uma sessão aberta da ligação, sem executar.
- **Eliminar** apaga uma entrada; **Limpar histórico** apaga tudo, com confirmação.

Em **Definições do histórico**, escolha o **Modo**:

- **Texto completo** (predefinição): grava o texto, exceto o que pareça conter palavras-passe.
- **Apenas metadados**: grava a data, a duração, o resultado e um código do comando.
- **Desativado**: não grava nada, e os rascunhos do editor não são guardados.

Defina também os **Dias de retenção** e o **Máximo de entradas** (predefinição: 90 dias e 10.000) e clique em **Guardar definições**. Os textos muito longos são truncados. O histórico fica apenas no seu computador.
