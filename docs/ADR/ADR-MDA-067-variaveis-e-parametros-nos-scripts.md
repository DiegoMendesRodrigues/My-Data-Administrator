# ADR-MDA-067: variáveis e parâmetros nos scripts

**Status:** Aprovado pelo responsável pelo produto (24/12/2026); implementado.
**Requisitos:** EFT §5.1 (variáveis de conexão e parâmetros reutilizáveis).

## Decisão

- `:nome` é um **parâmetro**: o valor vai separado do SQL, com tipo texto, número, data, sim/não ou nulo, no marcador do driver (`@`, `:` no Oracle, `$` no DuckDB).
- `${nome}` é uma **variável**: um trecho de texto escrito no SQL antes de executar. Não protege contra injeção; a janela mostra o SQL resultante.
- Ao executar um script com campos, uma janela pergunta cada um uma vez. Sem campos, nada muda. Os valores são lembrados por conexão, **só na memória**.
- Ordem: escrever as variáveis, dividir, classificar e avaliar o risco, ligar os parâmetros. O Security Engine julga o texto que o servidor recebe.
- A detecção usa o lexer do SQL Engine: ignora textos, identificadores entre aspas, comentários, corpos entre `$$`, `::`, fatias de vetor, `:new`/`:old` e, para parâmetros, o corpo de gatilhos, procedimentos e funções.
- A confirmação vale para o texto **e os valores**: outro valor pede confirmação de novo.
- Histórico e auditoria guardam o texto digitado, com os nomes; nenhum valor vai para histórico, auditoria ou log.
- Um resultado de script com campos não oferece reexecução, exportação nem edição, pois o texto sozinho não é o que foi executado.
- Só bancos relacionais.

## Fora

`@set`, valores salvos em disco, bancos não relacionais, `?` e parâmetros em "Explicar plano".

## Limites conhecidos

Um campo dentro de texto ou de identificador entre aspas não é substituído. Db2 nunca foi testado; PostgreSQL, MySQL e MariaDB não foram executados localmente.
