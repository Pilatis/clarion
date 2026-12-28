using Clarion.Core.Formatting;
using Clarion.Core.QuickActions;

namespace Clarion.Core.Assistant;

/// <summary>Como a Clari está quando responde (o app escolhe a expressão dela).</summary>
public enum ClariTone
{
    Happy,
    Pointing,
    Worried,
    Celebrating,
    Searching,
}

/// <summary>Um botão de ação que a Clari oferece. <c>chat:</c> continua a conversa; o resto é um comando do app.</summary>
public sealed record ChatAction(string Label, string CommandId);

/// <summary>Uma resposta: uma ou mais falas e os botões que vêm junto.</summary>
public sealed record ChatReply(IReadOnlyList<string> Messages, IReadOnlyList<ChatAction> Actions, ClariTone Tone = ClariTone.Happy);

/// <summary>O que a Clari sabe do PC na hora de responder.</summary>
public sealed record ChatContext(
    int? HealthScore = null,
    double MemoryPercent = 0,
    long? DiskFreeBytes = null,
    long? DiskTotalBytes = null,
    long? ReclaimableBytes = null,
    int Hour = 12);

/// <summary>
/// A "cabeça" da Clari no chat. Não é uma IA: reconhece o assunto pelas palavras (sem ligar
/// para acento e maiúscula), responde com frases prontas que variam e sempre termina com
/// ações claras. Os números vêm do <see cref="ChatContext"/>, então a resposta fala do PC de verdade.
/// </summary>
public sealed class ClariBrain(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;

    // Assunto → palavras que indicam o assunto. Palavras curtas valem como começo de palavra.
    private static readonly (string Topic, string[] Words)[] s_topics =
    [
        ("oi", ["oi", "ola", "eai", "e ai", "opa", "bom dia", "boa tarde", "boa noite", "hey", "salve"]),
        ("obrigado", ["obrigad", "valeu", "vlw", "brigad", "thanks", "show", "top", "perfeito"]),
        ("tchau", ["tchau", "ate mais", "falou", "flw", "bye", "fui"]),
        ("status", ["como esta", "como ta", "status", "saude", "situacao", "diagnostico", "analise geral", "relatorio"]),
        ("internet", ["internet", "wifi", "wi fi", "wi-fi", "ping", "conexao", "roteador", "operadora", "dns", "rede caindo", "lag no jogo"]),
        ("pecas", ["saude do pc", "saude do meu pc", "saude do ssd", "saude do hd", "saude do disco", "vida do ssd", "vida do hd", "vida do disco", "peca", "temperatura", "esquentando", "quente", "ficha tecnica", "configuracao do", "configuracoes do pc", "especificac", "hardware", "meu processador", "minha placa", "bateria", "disco falhando", "hd falhando", "ssd falhando"]),
        ("lento", ["lento", "devagar", "travando", "trava", "lag", "pesado demais", "demorando", "congel", "melhorar desempenho", "acelerar", "rapido"]),
        ("drivers", ["driver", "drive de", "placa de video", "atualizar driver", "dispositivo", "gerenciador de dispositivos"]),
        ("agendada", ["agend", "toda semana", "todo dia", "semanal", "lembrar de limpar", "analise automatica", "analisar sozinh"]),
        ("memoria", ["memoria", "ram", "otimizar", "liberar memoria"]),
        ("disco", ["disco", "espaco", "cheio", "armazenamento", "hd", "ssd", "sem espaco", "lotado"]),
        ("limpar", ["limpar", "limpeza", "lixo", "temporari", "faxina", "sujeira"]),
        ("programas", ["desinstal", "remover programa", "tirar programa", "programas instalados", "apagar programa", "excluir programa"]),
        ("duplicados", ["duplicad", "repetid", "copias", "cópias", "iguais", "mesma foto", "dois iguais"]),
        ("arquivos", ["arquivo grande", "arquivos grandes", "arquivos pesados", "pesado", "maiores", "ocupando", "video", "filme"]),
        ("navegador", ["navegador", "chrome", "edge", "firefox", "brave", "historico", "cache", "cookies"]),
        ("inicializacao", ["inicializa", "ligar", "liga", "boot", "iniciar com", "abre sozinho", "comeca com"]),
        ("processos", ["processo", "programa travado", "nao responde", "fechar programa", "finalizar", "gerenciador", "tarefas", "cpu"]),
        ("seguro", ["seguro", "perigo", "apagar", "apaga", "deletar", "risco", "confia", "lixeira", "perder"]),
        ("tema", ["tema", "escuro", "claro", "dark", "light", "aparencia", "cor"]),
        ("ajuda", ["ajuda", "como usar", "tutorial", "tour", "o que voce faz", "o que da", "funcoes", "menu", "help"]),
        ("quem", ["quem e voce", "quem voce", "seu nome", "clari", "voce e", "robo", "ia", "inteligencia"]),
        ("piada", ["piada", "engracad", "conta uma", "divert"]),
    ];

    public static IReadOnlyList<ChatAction> Suggestions { get; } =
    [
        new("Como está meu PC?", "chat:status"),
        new("Meu PC está lento", "chat:lento"),
        new("Liberar espaço", "chat:disco"),
        new("Liberar memória", "chat:memoria"),
    ];

    /// <summary>A primeira mensagem quando o chat abre.</summary>
    public ChatReply Welcome(ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var greeting = context.Hour switch
        {
            < 5 => "Oi! Trabalhando tarde, hein?",
            < 12 => "Bom dia!",
            < 18 => "Boa tarde!",
            _ => "Boa noite!",
        };
        return new ChatReply(
            [$"{greeting} Eu sou a Clari, a assistente do Clarion.", Pick("Me conta o que você precisa, ou escolhe uma opção aqui embaixo:", "Em que posso ajudar hoje? Pode escrever ou tocar numa opção:")],
            Suggestions);
    }

    /// <summary>Descobre o assunto de uma mensagem. Nulo quando não entendeu.</summary>
    public static string? Classify(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var q = " " + CommandMatcher.Normalize(text).Replace('?', ' ').Replace('!', ' ').Replace(',', ' ').Replace('.', ' ') + " ";
        string? best = null;
        var bestScore = 0;
        foreach (var (topic, words) in s_topics)
        {
            var score = 0;
            foreach (var word in words)
            {
                // Expressões com espaço contam mais; palavras soltas casam com o começo de uma palavra
                if (q.Contains(" " + word, StringComparison.Ordinal))
                {
                    score += word.Contains(' ', StringComparison.Ordinal) ? 3 : 2;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = topic;
            }
        }

        return best;
    }

    /// <summary>Responde ao que a pessoa digitou.</summary>
    public ChatReply Reply(string text, ChatContext context) => Topic(Classify(text) ?? "?", context);

    /// <summary>Responde a um assunto (também usado pelos botões <c>chat:</c>).</summary>
    public ChatReply Topic(string topic, ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var memory = $"{context.MemoryPercent:0}%";
        var free = context.DiskFreeBytes is { } f ? ByteSize.Format(f) : null;
        var reclaim = context.ReclaimableBytes is > 0 ? ByteSize.Format(context.ReclaimableBytes.Value) : null;

        return topic switch
        {
            "oi" => new([Pick("Oi! Que bom te ver por aqui.", "Olá! Tudo certo por aí?", "Oi, oi! Pronta para ajudar.")
                , "Quer que eu dê uma olhada no PC?"], Suggestions),

            "obrigado" => new([Pick("Por nada! Qualquer coisa é só chamar.", "Imagina! Adoro deixar tudo limpinho.", "De nada! Seu PC agradece também.")],
                [new("Ver como está o PC", "chat:status"), new("Voltar ao início", "ir:inicio")], ClariTone.Celebrating),

            "tchau" => new([Pick("Até mais! Eu fico de olho na memória enquanto isso.", "Tchau! Se precisar, estou aqui no cantinho.")], [], ClariTone.Happy),

            "status" => Status(context, memory, free, reclaim),

            "lento" => new(
                [
                    "Vamos resolver isso! Quando o PC fica lento, normalmente é uma destas três coisas:",
                    $"1. Memória cheia (agora está em {memory}).\n2. Muitos programas abrindo com o Windows.\n3. Algum programa usando muito processador.",
                    "Por qual você quer começar?",
                ],
                [new("Liberar memória agora", "liberar-memoria"), new("Ver inicialização", "ir:inicializacao"), new("Ver processos", "ir:processos")],
                ClariTone.Pointing),

            "internet" => new(
                [
                    "Na página Conexão eu testo o caminho do PC até a internet e mostro onde trava: no seu Wi-Fi, na operadora ou mais longe.",
                    "O que der para melhorar por aqui eu ajusto, meço de novo e desfaço o que não ajudar. Defeito no roteador ou na operadora eu só consigo mostrar.",
                ],
                [new("Testar a conexão", "testar-conexao"), new("Reparar a internet", "reparar-internet")],
                ClariTone.Searching),

            "pecas" => new(
                [
                    "Na página Saúde do PC eu pergunto direto a cada disco a vida que resta, a temperatura e os erros, e aviso antes de um deles parar.",
                    "Lá também tem todas as peças do computador e a ficha técnica em PDF, para suporte ou para vender o PC.",
                ],
                [new("Conferir as peças", "conferir-pecas"), new("Ver a configuração", "configuracao-pc"), new("Baixar a ficha técnica", "ficha-tecnica")],
                ClariTone.Searching),

            "memoria" => new(
                [
                    $"A memória está em {memory} agora. " + (context.MemoryPercent >= 80 ? "Está bem cheia, vale liberar." : context.MemoryPercent >= 60 ? "Dá para dar uma aliviada." : "Está tranquila, mas posso otimizar mesmo assim."),
                    "Liberar memória não fecha nenhum programa: eu só peço ao Windows para tirar da RAM o que eles não estão usando.",
                ],
                [new("Liberar memória agora", "liberar-memoria"), new("Abrir a página de memória", "ir:memoria")],
                context.MemoryPercent >= 80 ? ClariTone.Worried : ClariTone.Pointing),

            "disco" => new(
                [
                    free is null ? "Vamos ver o espaço do disco." : $"Você tem {free} livres no disco" + (context.DiskTotalBytes is { } t ? $" de {ByteSize.Format(t)}." : "."),
                    reclaim is null
                        ? "Tenho dois caminhos: limpar o lixo (temporários, caches, Lixeira) ou achar os arquivos que mais ocupam espaço."
                        : $"Só de lixo eu achei {reclaim} que dá para tirar sem risco. Também posso achar os arquivos que mais ocupam espaço.",
                ],
                [new("Limpar o lixo", "limpeza-rapida"), new("Achar arquivos pesados", "arquivos-pesados"), new("Isso é seguro?", "chat:seguro")],
                context.DiskFreeBytes is { } fb && context.DiskTotalBytes is { } tb && tb > 0 && (double)fb / tb < 0.1 ? ClariTone.Worried : ClariTone.Pointing),

            "limpar" => new(
                [
                    reclaim is null ? "Bora fazer uma faxina!" : $"Bora! Já sei que tem uns {reclaim} de lixo por aí.",
                    "Eu analiso, te mostro a lista e só apago depois que você confirmar.",
                ],
                [new("Limpeza rápida", "limpeza-rapida"), new("Só analisar primeiro", "analisar-lixo")],
                ClariTone.Pointing),

            "arquivos" => new(
                [
                    "Eu leio o disco inteiro e mostro um mapa com o que mais ocupa espaço, por pasta e por tipo.",
                    "Clicando com o botão direito num arquivo, dá para abrir, ver de onde veio ou mandar para a Lixeira. Nada é apagado direto.",
                ],
                [new("Analisar arquivos pesados", "arquivos-pesados")],
                ClariTone.Searching),

            "navegador" => new(
                [
                    "O cache e o histórico do Chrome, Edge, Brave e Firefox entram na limpeza.",
                    "Só uma coisa: se o navegador estiver aberto, eu pulo ele e aviso. Nunca fecho nada por conta própria.",
                ],
                [new("Analisar o lixo", "analisar-lixo")],
                ClariTone.Pointing),

            "agendada" => new(
                [
                    "Eu posso procurar lixo sozinha toda semana ou todo dia, no horário que você escolher em Configurações.",
                    "Eu só analiso e aviso quanto achei. Limpar continua sendo com o seu sim.",
                ],
                [new("Abrir configurações", "ir:configuracoes")],
                ClariTone.Pointing),

            "drivers" => new(
                [
                    "Na página Drivers eu mostro cada dispositivo com versão, data e se o Windows relatou algum problema.",
                    "Eu aponto os antigos e os com problema e levo você ao lugar certo para atualizar. Eu nunca instalo nem troco driver sozinha.",
                ],
                [new("Abrir drivers", "ir:drivers")],
                ClariTone.Pointing),

            "programas" => new(
                [
                    "Na página Programas você vê tudo que está instalado, com tamanho e data.",
                    "Eu abro o desinstalador do próprio programa e, quando ele termina, mostro as pastas que sobraram para mandar para a Lixeira. Nada sai sem você confirmar.",
                ],
                [new("Abrir programas", "ir:programas")],
                ClariTone.Pointing),

            "duplicados" => new(
                [
                    "Na página Duplicados eu comparo o conteúdo dos arquivos, não só o nome, e acho fotos, vídeos e downloads repetidos.",
                    "Uma cópia sempre fica (eu sugiro a original) e as outras vão para a Lixeira, só depois que você confirmar.",
                ],
                [new("Procurar duplicados", "ir:duplicados")],
                ClariTone.Pointing),

            "inicializacao" => new(
                [
                    "Programas que abrem junto com o Windows deixam o PC mais lento para ligar.",
                    "Na página de Inicialização você vê cada um com o impacto e liga ou desliga com um clique. Dá para voltar quando quiser.",
                ],
                [new("Abrir inicialização", "ir:inicializacao")],
                ClariTone.Pointing),

            "processos" => new(
                [
                    "Na página de Processos você vê tudo que está rodando, quanto cada um usa de CPU e memória.",
                    "Pelo botão direito dá para liberar a memória de um programa, mudar a prioridade ou finalizar (eu sempre pergunto antes).",
                ],
                [new("Abrir processos", "ir:processos"), new("Ver a análise", "ir:analise")],
                ClariTone.Pointing),

            "seguro" => new(
                [
                    "Pode ficar tranquilo! Minhas regras:",
                    "• Nada é apagado sem eu mostrar a lista e você confirmar.\n• Arquivos pesados vão para a Lixeira, nunca são apagados direto.\n• Arquivos do Windows e de programas ficam protegidos.\n• Não fecho nenhum programa sem perguntar.",
                ],
                [new("Limpar o lixo", "limpeza-rapida"), new("Valeu!", "chat:obrigado")],
                ClariTone.Happy),

            "tema" => new(["Claro! Troco o tema para você."], [new("Alternar tema", "tema")], ClariTone.Pointing),

            "ajuda" => new(
                [
                    "Eu cuido de quatro coisas: limpar o lixo, achar arquivos pesados, manter a memória leve e mostrar o que deixa o PC lento.",
                    "Quer que eu te mostre cada parte do app num tour rapidinho?",
                ],
                [new("Ver o tour", "tour"), new("Como está meu PC?", "chat:status")],
                ClariTone.Pointing),

            "quem" => new(
                [
                    Pick("Eu sou a Clari! Uma robozinha que vive dentro do Clarion e adora um PC limpinho.", "Sou a Clari, a assistente do Clarion. Não sou uma IA de verdade, mas entendo bastante de faxina!"),
                    "Pergunta o que quiser sobre o seu PC.",
                ],
                Suggestions,
                ClariTone.Celebrating),

            "piada" => new(
                [Pick(
                    "Por que o computador foi ao médico? Porque estava com vírus! ...tá, essa foi fraca.",
                    "Qual é o lugar favorito do arquivo temporário? A Lixeira. Ele sempre acaba lá!",
                    "O que o PC falou depois da limpeza? \"Nossa, me sinto mais leve!\"")],
                [new("Mais uma!", "chat:piada"), new("Como está meu PC?", "chat:status")],
                ClariTone.Celebrating),

            _ => new(
                [
                    Pick("Hmm, essa eu não entendi.", "Ops, não peguei essa.", "Acho que essa passou por mim."),
                    "Eu sei ajudar com limpeza, espaço, memória, programas e o que deixa o PC lento. Tenta uma destas:",
                ],
                Suggestions,
                ClariTone.Worried),
        };
    }

    private static ChatReply Status(ChatContext context, string memory, string? free, string? reclaim)
    {
        var lines = new List<string>();
        var actions = new List<ChatAction>();
        var tone = ClariTone.Happy;

        if (context.HealthScore is { } score)
        {
            lines.Add(score >= 80
                ? $"Seu PC está ótimo: índice de saúde {score} de 100!"
                : score >= 55
                    ? $"Seu PC está ok, índice de saúde {score} de 100. Dá para melhorar."
                    : $"Seu PC precisa de atenção: índice de saúde {score} de 100.");
            tone = score >= 80 ? ClariTone.Celebrating : score >= 55 ? ClariTone.Pointing : ClariTone.Worried;
        }

        var details = new List<string> { $"• Memória: {memory} em uso" };
        if (free is not null)
        {
            details.Add($"• Disco: {free} livres");
        }

        if (reclaim is not null)
        {
            details.Add($"• Lixo encontrado: {reclaim}");
            actions.Add(new ChatAction($"Limpar {reclaim}", "limpeza-rapida"));
        }
        else
        {
            actions.Add(new ChatAction("Procurar lixo", "analisar-lixo"));
        }

        lines.Add(string.Join("\n", details));
        if (context.MemoryPercent >= 70)
        {
            actions.Add(new ChatAction("Liberar memória", "liberar-memoria"));
        }

        actions.Add(new ChatAction("Abrir o início", "ir:inicio"));
        lines.Add("O que você quer fazer?");
        return new ChatReply(lines, actions, tone);
    }

    private string Pick(params string[] options) => options[_random.Next(options.Length)];
}
