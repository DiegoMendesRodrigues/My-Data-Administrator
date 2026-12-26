# Política de segurança

## Versões suportadas

O projeto está em desenvolvimento e ainda não tem release pública. Depois da primeira release, só a versão mais recente recebe correções de segurança.

## Como relatar uma vulnerabilidade

**Não abra issue pública para vulnerabilidades.**

Use o relato privado do GitHub: aba **Security** do repositório → **Report a vulnerability**. Informe:

- versão, sistema operacional e conector afetados;
- passos para reproduzir e impacto esperado;
- logs **sanitizados** (sem senhas, tokens, connection strings ou dados de clientes).

Confirmamos o recebimento em até 7 dias e combinamos com quem relatou a divulgação após a correção.

## Escopo

Interessam especialmente: exposição de credenciais (cofre do sistema, logs, arquivos locais), execução de comandos não autorizada, gravação sem a confirmação ou apesar do perfil somente leitura, vazamento de linhas de dados para logs, auditoria ou histórico, validação de TLS, envio de dados a provedores de IA sem consentimento e vulnerabilidades em drivers redistribuídos.

A aplicação não substitui as permissões do SGBD: uma ação que o próprio banco autoriza ao usuário não é, por si só, vulnerabilidade do My Data Administrator.
