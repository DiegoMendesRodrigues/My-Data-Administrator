# Fase 13 — Aceite manual

**Status:** pendente. Os itens abaixo não são cobertos por testes automatizados. Anote o sistema, a data e o resultado de cada um.

## Transação manual (ADR-MDA-089)

1. Desligar a confirmação automática, alterar dados, confirmar em uma vez e desfazer em outra, em PostgreSQL, SQL Server e MySQL.
2. Fechar a sessão e o aplicativo com transação pendente.

## Túnel SSH e proxy (ADR-MDA-088)

1. Criar conexão PostgreSQL por um bastion, conferir a impressão digital, testar e abrir.
2. Repetir com chave privada com frase-senha.
3. Trocar a chave do servidor, ver a recusa, remover a antiga em Preferências e confiar na nova.
4. `verify-full` pelo túnel em PostgreSQL, MySQL e SQL Server.
5. MongoDB e CouchDB por um proxy SOCKS5, e SSH atrás de um proxy HTTP.
6. Backup e restauração pelo túnel.
7. No Linux, permissões do arquivo da chave.

## ODBC (ADR-MDA-090)

1. Criar um perfil só pela interface, no Windows e no Linux, com um DSN e com um driver.
2. Linux sem unixODBC.
3. Cancelar uma consulta longa e exportar um resultado.

## Depurador PL/pgSQL (ADR-MDA-091)

Faça cada roteiro nos dois modos; a tela diz qual está em uso. O modo `pldebugger` exige o plugin carregado, a extensão criada no banco e um superusuário.

1. Menu **Depurar** de uma função com argumentos, laço e `RECORD`: passo a passo, pontos de parada, continuar e variáveis.
2. Pausar uma função em laço longo; incluir um ponto de parada com ela rodando.
3. Parar no meio e conferir que nada mudou; terminar, manter as alterações e conferir a gravação.
4. Fechar a conexão e o aplicativo com a função parada: nada fica gravado nem bloqueado (`pg_locks`, `pg_stat_activity`).
5. Perfil de produção pede confirmação; perfil somente leitura recusa.
6. Recusas: `SECURITY DEFINER`, `COMMIT` no corpo, função de trigger, linguagem SQL, réplica.
7. Servidor com `log_min_messages = notice`: as variáveis não são lidas e o log do servidor não as contém.
8. Serviços gerenciados (RDS, Cloud SQL, Azure), se houver conta: privilégio `TEMP`, tempos limite e o modo oferecido.
9. Teclado e leitor de tela (NVDA e Orca): F9 continua, F10 avança, Shift+F9 para; caixas de ponto de parada, linha atual e variáveis.

## Revisão de segurança (28/12/2026, do código do depurador)

- Valores de variáveis e argumentos ficam na memória e na tela; a auditoria guarda só o hash SHA-256 da definição com os argumentos e não há log deles no aplicativo.
- A cópia temporária usa o nome citado pelo servidor (`quote_ident`); os argumentos vão como parâmetros; no modo `pldebugger` as funções da extensão são chamadas com o esquema dela.
- `SECURITY DEFINER` é recusado nos dois modos.
- Limite conhecido: o que a rotina faz com sequências, `dblink`, programas e bloqueios de sessão não é desfeito; a tela avisa quando os acha no corpo, por busca de texto, que não vê o que as rotinas chamadas fazem.
- Cada depuração abre duas sessões próprias, que contam no limite de sessões da conexão.
