# O que a Clari sabe

Tudo o que a Clari responde no chat está nos arquivos `.txt` desta pasta. Dá para ensinar um assunto novo sem mexer no código: escreva, compile e pergunte. Os testes (`dotnet test tests/Clarion.Core.Tests`) avisam se algo ficou errado.

## Um assunto

```
== pasta-termica | Pasta térmica
tom: apontando
frases: trocar a pasta térmica | preciso passar pasta térmica
frases: a pasta térmica secou
tags: thermal paste
botoes: Conferir as peças > conferir-pecas
veja: temperatura, limpeza-fisica
resposta: A pasta térmica leva o calor do processador para o cooler.

{temperaturas}
passos: 1. Desligue o PC e tire da tomada.
2. Limpe a pasta velha com álcool isopropílico.
porque: Ela seca com os anos e para de levar o calor.
```

| Campo | Para que serve |
| --- | --- |
| `== id \| Título` | Começa o assunto. O título também aparece nos botões. |
| `frases` | Jeitos de perguntar, separados por `\|`. É o que mais ajuda: a Clari treina com elas. Pode ter várias linhas. Escreva como as pessoas falam. |
| `tags` | Palavras soltas que também levam ao assunto. |
| `tom` | A expressão dela: `feliz`, `apontando`, `preocupada`, `comemorando` ou `procurando`. |
| `faz` | O comando que roda quando a pessoa pede ("limpa o PC") em vez de perguntar. |
| `botoes` | `Texto > comando`, separados por `\|`. |
| `veja` | Assuntos próximos, oferecidos como botões. |
| `resposta` | Obrigatória. Uma linha em branco separa uma fala da outra. |
| `passos` | Resposta para "como faço isso?". |
| `porque` | Resposta para "por quê?". |
| `cuidado` | Resposta para "é perigoso?". |
| `persiste` | Resposta para "não funcionou". |
| `mais` | Resposta para "explica melhor". |

## Dados do PC no texto

`{processador}`, `{livre}`, `{temperaturas}` e os outros nomes em `PcFacts.Names` viram o valor lido neste PC.

- Se o dado falta, a fala inteira some. Com `??` dá para deixar outra no lugar: `Você tem {ram}. ?? Não consegui ler a memória.`
- `||` separa versões da mesma fala: ela sorteia uma.

## Comandos

- `ir:protecao` abre uma página do Clarion.
- `chat:temperatura` continua a conversa em outro assunto, e `chat:temperatura/passos` em um pedaço dele.
- `config:display` abre uma tela das Configurações do Windows (o que vem depois de `ms-settings:`).
- Os outros, como `liberar-memoria`, são as ações da busca do Clarion (Ctrl+K).

## Palavras

`palavras.txt` é o vocabulário: gírias e abreviações, sinônimos, palavras que não dizem nada, palavras de computador e palavras de outros assuntos. Se a Clari confunde duas coisas, quase sempre basta acrescentar frases no assunto certo; se ela não conhece uma palavra, acrescente aqui.

## A prova

`tests/Clarion.Core.Tests/Assistant/perguntas-prova.txt` tem perguntas que **não** estão na base, para medir se ela entende jeitos novos. Não copie de lá para cá: a nota perderia o valor. `perguntas-fora.txt` tem perguntas que não são de computador, e o certo é ela dizer que não sabe.
