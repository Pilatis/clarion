# Clarion

![Clarion](assets/brand/banner.png)

Clarion é um app para Windows que cuida do PC num lugar só: libera espaço em disco, mantém a memória sob controle, acha arquivos repetidos, ajuda a proteger contra ameaças e melhora a conexão. Tudo numa interface própria, com a Clari, a mascote do app, explicando cada passo.

> Status: em desenvolvimento ativo, a caminho da versão 1.0. Feito em C# com .NET 10 e WPF.

## O que ele faz

**Tela inicial**

- Índice de saúde de 0 a 100 que junta espaço livre no disco, uso de memória e o que dá para liberar, e diz em uma frase onde vale agir primeiro.
- Memória ao vivo com gráfico do último minuto e números rápidos: processador com minigráfico, total para liberar, disco, temporários, navegadores e Lixeira.
- A primeira análise roda sozinha ao abrir (ela só lê arquivos).

**Proteção**

- Página própria e um cartão na tela inicial com a situação do antivírus do Windows. Sem resposta do Windows, o app diz que não conseguiu conferir e nunca mostra "protegido".
- Verificação rápida, completa, de um arquivo, de uma pasta ou offline, atualização da lista de vírus e remoção de ameaças pelo Microsoft Defender, sem sair do app.
- Para revisar: o app pergunta sobre programas que abrem com o Windows ou foram baixados e têm algum sinal de risco (fingem ser documento, foram alterados depois de assinados, rodam um comando escondido, não têm assinatura). Nada é bloqueado, e o que você libera só volta a ser perguntado se o arquivo mudar.
- Quarentena do Defender com opção de restaurar, e histórico do que foi achado e feito.
- Avisa pela bandeja quando algo precisa de atenção. Dá para desligar por 1 hora, até reiniciar ou até ligar de novo; o antivírus do Windows continua ligado.
- Quem encontra e remove vírus é o Defender. O Clarion faz os pedidos a ele e aponta o que vale conferir.

**Saúde do PC**

- Lê direto de cada disco a vida que resta no SSD, a temperatura, as horas de uso, os dados gravados e os setores com defeito (NVMe, SATA e a maioria dos adaptadores USB).
- Avisa pela bandeja quando um disco dá sinais de que pode parar, e faz a cópia dos arquivos dele para outro lugar.
- Mostra a temperatura do processador, lida direto do sensor pelo driver livre PawnIO, que o instalador inclui e dá para desmarcar ou remover depois.
- Mostra a temperatura da placa de vídeo, a saúde da bateria do notebook e o que o Windows registrou nos últimos 30 dias: desligamentos inesperados, telas azuis e erros de disco ou de peças.
- Configuração completa em um desenho da placa-mãe: processador, memória e encaixes livres, vídeo, discos, monitores, rede, som, Windows e segurança.
- Ficha técnica em PDF ou texto. Números de série, nome do PC e endereços de rede só entram se você marcar.
- Histórico de temperatura e desgaste de 24 horas, 7 e 30 dias, guardado só no PC.
- O que uma peça não informa aparece como "Não informado". O app não estima nem inventa números.

**Limpeza de armazenamento**

- Analisa temporários do usuário e do Windows, Lixeira, cache de miniaturas, relatórios de erro, cache do Windows Update e cache da placa de vídeo.
- Encontra cache, histórico e cookies do Chrome, Edge, Brave, Vivaldi, Opera, Opera GX e Firefox, perfil por perfil.
- Encontra o cache do Discord, do Teams e do Spotify, sem tocar em conversas nem no login.
- Encontra o cache das ferramentas de programação instaladas: npm, npx, Yarn, Electron, pip, NuGet, Cargo, Go, Composer, VS Code e Cursor. Seus projetos e a `node_modules` de cada um não são tocados.
- Mostra quanto cada categoria ocupa antes de apagar qualquer coisa.
- Pede confirmação com o resumo do que vai sair, e mostra no final o que foi liberado e o que foi mantido.

**Memória**

- Mostrador e gráfico do uso de RAM em tempo real. O ícone da bandeja mostra a logo, com um ponto amarelo ou vermelho quando a memória fica alta (ou o percentual, se preferir).
- Fica sempre rodando para medir: abre com o Windows, aparece na lista de inicialização do Windows e continua na bandeja ao fechar a janela.
- Liberação manual em um clique: memória dos programas abertos, lista em espera e cache de arquivos do sistema.
- Limpeza automática quando o uso passa de um limite, com intervalo mínimo entre limpezas, e limpeza agendada.
- Programas ignorados escolhidos numa lista dos programas abertos, com busca e ícone (jogos, gravação de tela).
- Mostra quanto foi liberado de verdade, medindo antes e depois.

**Por que meu PC está lento?**

- Um botão na tela inicial: em uns 10 segundos, mede processador, memória, disco, inicialização e internet e diz o motivo em português, do que mais pesa para o que menos pesa.
- Usa a Saúde do PC para dizer quando o motivo é o próprio disco: avisando defeito, quente demais ou um HD que não dá conta.
- Aponta o programa responsável e já oferece o que resolve: liberar memória, diminuir a prioridade, finalizar (sempre com confirmação), limpar o disco, escolher o que abre com o Windows ou reparar a internet.
- Só mostra motivos com uma medição por trás. Se está tudo bem, ou se algo não deu para medir, diz isso.
- Depois de resolver, mede de novo e mostra o antes e o depois.

**Análise**

- Uso de CPU e memória ao vivo em um gráfico só, e os indicadores principais.
- Ranking dos programas que mais consomem, por memória ou CPU, com os processos de cada um somados.
- Gráfico de rosca com a divisão da memória entre os maiores programas.

**Arquivos pesados**

- Mapa das pastas de um disco, do maior para o menor, e lista dos arquivos que mais ocupam espaço, com filtro por tipo.
- Diz de onde cada arquivo veio (Downloads, Docker, emulador do Android...) para ficar fácil decidir.
- Só manda para a Lixeira, nunca apaga direto, e sempre com confirmação.

**Duplicados**

- Acha arquivos idênticos pelo conteúdo, não pelo nome: compara tamanho, uma amostra e por fim o arquivo inteiro (SHA-256).
- Pastas copiadas inteiras aparecem num cartão só, com "Manter esta pasta" e um botão de Lixeira por cartão, além do botão geral no topo.
- Deixa de fora o Windows, Arquivos de Programas, dados de programas, jogos, pastas de ferramentas de código (`.git`, `node_modules`, `bin`/`obj`), arquivos de programa e arquivos ocultos ou só na nuvem.
- Cada grupo sempre mantém uma cópia, e tudo vai para a Lixeira.

**Programas**

- Lista os programas instalados com tamanho e data, e desinstala usando o desinstalador do próprio programa.
- Depois, procura sobras (pastas que ficaram para trás) com regras conservadoras e só manda para a Lixeira o que você marcar.

**Inicialização**

- O que abre junto com o Windows, com o impacto de cada item, para ligar ou desligar.

**Drivers**

- Lista os drivers do PC por categoria, aponta os antigos, com problema ou sem assinatura, e mostra onde atualizar (site do fabricante ou Windows Update). Nunca instala nada sozinho.

**Processos**

- Lista completa do que está aberto, agrupada por programa, com busca e ordenação por memória, CPU ou nome.
- Ações: finalizar (sempre com confirmação), liberar a memória só daquele programa, mudar a prioridade, abrir o local do arquivo e ignorar na limpeza de memória.
- Processos essenciais do Windows ficam protegidos e não podem ser finalizados.

**Conexão**

- Testa o caminho do PC até o roteador, a operadora e a internet, e diz em qual trecho está o atraso ou a perda. Quando o roteador ou uma VPN não responde ao teste, o app não aponta culpado.
- Otimiza em um clique: prefere a rede de 5 GHz, usa o DNS mais rápido e tira a economia de energia do Wi-Fi na tomada. Cada ajuste é medido antes e depois; o que não ajuda é desfeito, e se a internet não voltar em 30 segundos também.
- Ping estável: com um jogo aberto, pede ao Windows para não procurar outras redes e volta ao normal quando o jogo fecha.
- Mostra quais apps usam a internet, pausa a internet de um app sem fechá-lo e limita as atualizações do Windows.
- Reparo em etapas, do mais leve ao mais forte, que para assim que a internet volta.
- Velocidade lida do contador do próprio Windows, segundo a segundo, e uso por app somado byte a byte, com os dois totais lado a lado para conferir.
- Histórico de 24 horas, 7 e 30 dias: ping (médio, menor e maior), oscilação, perda, tempo sem internet, dados baixados e enviados, picos e sinal do Wi-Fi, com os detalhes de cada hora ou dia.
- Quedas com causa provável, aviso pela bandeja e um resumo para mandar ao suporte da operadora.
- Desinstalar o Clarion devolve a rede ao que era.

**Clari e busca**

- Chat com a Clari, que entende perguntas do jeito que a pessoa escreve, com gíria e erro de digitação, sobre qualquer coisa de computador: peças, Windows, internet, segurança, programas e jogos.
- Ela responde com os dados do próprio PC ("qual placa de vídeo eu tenho?", "o que está comendo minha memória?"), lembra do assunto da conversa ("e como faço isso?") e executa pedidos diretos ("libera a memória").
- Tudo roda no PC, sem internet e sem IA generativa: são textos escritos à mão, escolhidos por um motor próprio que treina com as frases da base. O que ela não sabe, ela diz que não sabe. Como ensinar um assunto novo: [LEIAME da base](src/Clarion.Core/Assistant/Knowledge/LEIAME.md).
- Tour de boas-vindas e busca de páginas e ações no topo da janela (Ctrl+K).
- Análise agendada: analisa o lixo no dia e hora escolhidos e avisa pela bandeja, sem limpar sozinho.

## Segurança

O app foi feito para nunca apagar o que não deve:

- Nada é apagado sem o usuário revisar e confirmar. O foco do diálogo começa em "Cancelar".
- Toda exclusão passa pelo `PathGuard`: o arquivo precisa estar dentro da pasta que autorizou a limpeza, sem `..` e sem seguir links simbólicos ou junções.
- Pastas como Documentos, Área de Trabalho, Downloads, a pasta do usuário e a do Windows nunca podem ser raiz de uma limpeza.
- Temporários só entram com mais de 24 horas, e arquivos modificados depois da análise são mantidos.
- Arquivos em uso são pulados, nunca forçados. Caches de navegador só são limpos com o navegador fechado.
- Histórico e cookies vêm desmarcados. O histórico do Firefox não é oferecido porque fica no mesmo banco que os favoritos.
- A limpeza de memória nunca encerra processos e ignora processos do sistema.
- O app abre como administrador, para não pedir permissão a cada ação. O Windows pergunta uma vez; depois, uma tarefa do Agendador abre o Clarion sem perguntar. Essa tarefa só é criada com o app instalado em Arquivos de Programas, pasta que só administradores alteram.
- Sites, pastas e arquivos abertos pelo Clarion abrem pelo Explorador, sem a permissão de administrador.
- Arquivos pesados, duplicados e sobras de programas só vão para a Lixeira, para dar para desfazer.

## Como rodar

Requisitos: Windows 10 ou 11 e o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Pilatis/clarion.git
cd clarion
dotnet run --project src/Clarion.App
```

Rodar os testes:

```powershell
dotnet test
```

Conferir as medições da conexão e a leitura das peças contra o próprio Windows (precisa de administrador e internet):

```powershell
dotnet test tests/Clarion.Windows.Tests
```

Gerar um executável único:

```powershell
dotnet publish src/Clarion.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Cada push na `main` também gera o executável pelo GitHub Actions (aba Actions, artefato `Clarion-win-x64`).

## Instalador

`src/Clarion.Setup` é um instalador próprio, com a identidade do app, feito em WPF sobre o .NET Framework 4.8 (já vem no Windows 10 e 11, então o instalador não precisa de nada antes). Ele instala em `Arquivos de Programas\Clarion` (pede administrador uma vez, porque o app roda como administrador), cria atalhos no Menu Iniciar e, se o usuário quiser, na Área de Trabalho, e aparece em "Aplicativos instalados" com um desinstalador que também tem a identidade do app. Versões antigas, que ficavam em `%LocalAppData%\Programs\Clarion`, são levadas para o lugar novo na atualização.

```bash
bash tools/gerar_instalador.sh   # gera artifacts/Clarion-Setup-<versão>.exe
```

O script publica o app, compacta a publicação, compila o desinstalador e embute os dois no instalador. A versão nova é preparada ao lado da antiga e só então trocada: se a atualização falhar no meio, a antiga continua funcionando. O desinstalador só apaga uma pasta que contém o `Clarion.exe` e pergunta antes de remover as preferências.

## Atualizações

O Clarion procura versões novas nas [Releases](https://github.com/Pilatis/clarion/releases) uma vez por dia e avisa pela bandeja. Instalar fica em Configurações > Atualizações e sempre depende de confirmação. O instalador baixado vai para uma pasta em ProgramData que só administradores alteram, e a impressão digital SHA-256 informada pelo GitHub é conferida no download e de novo antes de abrir o instalador. Sem impressão digital, a versão é ignorada.

Para publicar uma versão, mude `<Version>` em `Directory.Build.props` e envie para a `main` (ou envie uma tag `v1.2.3`). Se essa versão ainda não tiver Release, o workflow `Publicar versão` testa, gera o instalador e cria a Release, usando como texto o arquivo `notas/v<versão>.md`, se existir.

## Arquitetura

| Projeto | Responsabilidade |
| --- | --- |
| `Clarion.Core` | Regras de limpeza, análise, monitor e limpeza de memória, preferências. Não depende de interface. |
| `Clarion.App` | Interface WPF (MVVM), temas claro e escuro, bandeja, injeção de dependências. |
| `Clarion.Core.Tests` | Testes xUnit do Core com sistema de arquivos em memória e relógio falso. |

Decisões principais:

- Acesso ao disco, processos, Lixeira e memória fica atrás de interfaces (`IFileSystem`, `IRecycleBin`, `IMemoryInfo`...). Por isso o motor é testado sem tocar no PC real, inclusive em Linux.
- Chamadas nativas do Windows usam `LibraryImport` e ficam concentradas em `Clarion.Core/Native`.
- O fluxo de limpeza tem três etapas separadas: `CleanupScanner` (só lê), `CleanupPlan` (o que o usuário confirmou) e `CleanupExecutor` (apaga, conferindo cada arquivo de novo).
- O monitor de memória usa `TimeProvider`, o que permite testar a limpeza automática sem esperar o tempo passar.
- A interface tem tema próprio, sem bibliotecas de UI de terceiros: estilos, mostrador em anel animado, gráfico e barra de composição foram desenhados para o app. Visual escuro com superfícies de vidro, turquesa e roxo, e versão clara com a mesma identidade.
- O índice de saúde (`HealthScore`) é uma regra simples e testada no Core: começa em 100 e perde até 40 pontos por disco cheio, 25 por memória alta e 20 por lixo encontrado. Ameaça pendente limita a nota a 40 e antivírus desligado, a 59.
- Fontes embutidas: [Inter](https://github.com/rsms/inter) e [Space Grotesk](https://github.com/floriankarsten/space-grotesk), ambas sob a SIL Open Font License (`src/Clarion.App/Fonts`).

## Identidade visual

O símbolo é um anel com uma abertura e um brilho de quatro pontas: o círculo do índice de saúde que se abre quando o PC fica limpo. Gradiente turquesa `#2DD4BF` para roxo `#8B5CF6` sobre o fundo `#07080C`; títulos em Space Grotesk e texto em Inter.

São quatro logos: nome, nome com ícone (horizontal e empilhada) e ícone. Os arquivos ficam em `assets/brand` (SVG e PNG, em versão clara e escura) e o ícone do app em `src/Clarion.App/Assets/Clarion.ico`. Todos são gerados por `tools/gerar_marca.py`, então uma mudança no desenho vale para tudo de uma vez.

## Próximos passos

- Página web do Clarion.
- Assinatura de código do instalador.

## Licença

[MIT](LICENSE). O instalador inclui programas de outros autores, com as licenças em [TERCEIROS.md](TERCEIROS.md).
