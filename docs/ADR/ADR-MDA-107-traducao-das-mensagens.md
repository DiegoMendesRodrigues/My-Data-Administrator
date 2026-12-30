# ADR-MDA-107: tradução das mensagens das camadas internas

- **Status:** proposto
- **Data:** 30/12/2026
- **Requisito:** RNF-MDA-015 (interface localizável)

## Contexto

A interface tem seis idiomas, mas as mensagens de Domain, Application, Engines e Connectors (erros, avisos de script,
diferenças de esquema) são escritas em inglês no código e apareciam em inglês em todos eles. São cerca de 1.100 textos.

## Decisão

1. O inglês das camadas internas é o texto canônico e a chave do catálogo `Presentation.Resources/Messages*.resx`
   (`Messages.resx` em pt-BR; pt-PT, es, de e fr; o inglês é a própria chave). `{0}` na chave casa o que foi interpolado.
2. A tradução acontece só na apresentação (`Messages.Translate`), no ponto em que o texto vai para a tela. Logs,
   auditoria e banco local continuam em inglês. `Error` não muda.
3. Texto de servidor e de driver não é nosso e aparece como chegou.
4. `MessageCatalogTests` lê os fontes e exige que o catálogo tenha exatamente os textos deles, nos cinco arquivos, com as
   mesmas lacunas; e que os view models não mostrem `Error.Message` sem traduzir.

## Consequências

- Mudar uma frase em inglês exige mudar o catálogo (o teste quebra).
- Mensagem nova precisa ser uma frase (terminar em `.`, `?`, `!` ou em `: {0}`) para o extrator achá-la; fragmento solto
  ou concatenado com variável fica sem tradução.
- Chave por código de erro foi descartada: há códigos com várias mensagens e exigiria mudar cerca de mil chamadas.
