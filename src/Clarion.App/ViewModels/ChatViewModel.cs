using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.Core.Assistant;

namespace Clarion.App.ViewModels;

/// <summary>Uma fala no chat: da Clari (com botões) ou da pessoa.</summary>
public sealed partial class ChatMessage(bool fromClari, string text, IReadOnlyList<ChatAction>? actions = null) : ObservableObject
{
    public bool FromClari { get; } = fromClari;

    public bool FromUser => !FromClari;

    public string Text { get; } = text;

    public string Time { get; } = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>Os botões somem depois que a pessoa escolhe um, para a conversa não virar um painel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActions))]
    public partial IReadOnlyList<ChatAction> Actions { get; set; } = actions ?? [];

    public bool HasActions => Actions.Count > 0;
}

/// <summary>
/// O chat com a Clari. A <see cref="ClariBrain"/> entende a frase e monta a resposta aqui no PC, com os
/// dados dele; pedidos ("libera a memória") já são executados. Para parecer uma conversa, ela "digita"
/// antes de cada fala, num tempo proporcional ao tamanho do texto.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject
{
    private const int ShortestPause = 400;
    private const int LongestPause = 1300;

    private readonly Func<Task<ChatContext>> _context;
    private readonly Func<string, Task> _run;
    private readonly Action<bool> _watch;
    private Task<ClariBrain>? _brain;

    /// <param name="context">O que se sabe do PC agora.</param>
    /// <param name="run">Executa um comando do app.</param>
    /// <param name="watch">O chat entrou ou saiu da tela: liga e desliga as leituras.</param>
    public ChatViewModel(Func<Task<ChatContext>> context, Func<string, Task> run, Action<bool> watch)
    {
        _context = context;
        _run = run;
        _watch = watch;
    }

    public ObservableCollection<ChatMessage> Messages { get; } = [];

    /// <summary>Atalhos sempre visíveis acima da caixa de texto.</summary>
    public IReadOnlyList<ChatAction> Suggestions => ClariBrain.Suggestions;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Input { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(ChooseCommand))]
    public partial bool IsTyping { get; set; }

    /// <summary>A expressão da Clari no topo do chat.</summary>
    [ObservableProperty]
    public partial MascotMood Mood { get; set; } = MascotMood.Happy;

    /// <summary>Chega mensagem nova com o chat fechado: mostra a bolinha no botão.</summary>
    [ObservableProperty]
    public partial bool HasUnread { get; set; }

    /// <summary>Avisa a tela para rolar até a última mensagem.</summary>
    public event EventHandler? MessageAdded;

    [RelayCommand]
    private async Task ToggleAsync()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            HasUnread = false;
            if (_brain is null)
            {
                // A base só é carregada na primeira conversa, para não pesar na abertura do Clarion
                _brain = Task.Run(() => new ClariBrain());
                await AnswerAsync((brain, context) => brain.Welcome(context));
            }
        }
    }

    /// <summary>A tela avisa quando o chat aparece ou some, inclusive com o app na bandeja.</summary>
    public void SetVisible(bool isVisible) => _watch(isVisible);

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    public async Task OpenAsync()
    {
        if (!IsOpen)
        {
            await ToggleAsync();
        }
    }

    private bool CanSend() => !IsTyping && !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var text = Input.Trim();
        Input = string.Empty;
        Add(new ChatMessage(false, text));
        ClearActions();
        await AnswerAsync((brain, context) => brain.Reply(text, context));
    }

    private bool CanChoose(ChatAction? action) => !IsTyping && action is not null;

    [RelayCommand(CanExecute = nameof(CanChoose))]
    private async Task ChooseAsync(ChatAction? action)
    {
        if (action is null)
        {
            return;
        }

        Add(new ChatMessage(false, action.Label));
        ClearActions();
        if (action.Topic is { } topic)
        {
            await AnswerAsync((brain, context) => brain.Topic(topic, context));
            return;
        }

        await PerformAsync(action.CommandId);
    }

    private async Task AnswerAsync(Func<ClariBrain, ChatContext, ChatReply> answer)
    {
        IsTyping = true;
        ChatReply reply;
        try
        {
            var brain = await _brain!;
            reply = answer(brain, await _context());
        }
        finally
        {
            IsTyping = false;
        }

        await SayAsync(reply);
        if (reply.Run is { } order)
        {
            await PerformAsync(order.CommandId);
        }
    }

    /// <summary>Uma ação do app: ela confirma, executa e depois comenta o resultado.</summary>
    private async Task PerformAsync(string id)
    {
        await SayAsync(new ChatReply([Starting(id)], [], ClariTone.Pointing));
        await _run(id);
        if (Finished(id, await _context()) is { } done)
        {
            await SayAsync(new ChatReply([done], [new("Como está meu PC?", "chat:status"), new("Valeu, Clari!", "chat:obrigado")], ClariTone.Celebrating));
        }
    }

    private static string Starting(string id) => id switch
    {
        "liberar-memoria" => "Deixa comigo! Liberando a memória...",
        "limpeza-rapida" => "Bora! Vou analisar e te mostrar a lista antes de apagar qualquer coisa.",
        "analisar-lixo" => "Procurando lixo... já te mostro o que achei.",
        "arquivos-pesados" => "Vou ler o disco inteiro. Pode demorar uns minutinhos, mas você acompanha a porcentagem.",
        "por-que-lento" => "Vou medir o que está pesando agora. Já já te mostro o culpado.",
        "verificar-virus" => "Chamando o antivírus para uma verificação rápida. Pode continuar usando o PC.",
        "testar-conexao" => "Testando a sua conexão. Leva uns segundinhos.",
        "reparar-internet" => "Abrindo o reparo da internet. Ele começa quando você confirmar.",
        "conferir-pecas" => "Vou conferir os discos, a temperatura e a bateria.",
        "configuracao-pc" => "Aqui estão todas as peças do seu PC!",
        "ficha-tecnica" => "Montando a ficha técnica do PC...",
        "tema" => "Trocando o tema!",
        "tour" => "Vamos lá! Vou te mostrar cada parte do app.",
        _ when id.StartsWith("ir:", StringComparison.Ordinal) => "Abrindo para você!",
        _ when id.StartsWith("config:", StringComparison.Ordinal) => "Abrindo essa parte das Configurações do Windows!",
        _ => "Feito!",
    };

    private static string? Finished(string id, ChatContext context) => id switch
    {
        "liberar-memoria" => $"Pronto! A memória está em {context.MemoryPercent:0}% agora.",
        "limpeza-rapida" or "analisar-lixo" => "Terminei por aqui. Os detalhes estão na página de Limpeza.",
        "testar-conexao" when context.Pc.Pages.Connection is { } result => $"Teste feito: {result}",
        "verificar-virus" when context.Pc.Pages.Protection is { } result => $"Sobre a verificação: {result}",
        _ => null,
    };

    private async Task SayAsync(ChatReply reply)
    {
        if (reply.Messages.Count == 0)
        {
            return; // um pedido vai direto para a ação, que já fala por si
        }

        Mood = reply.Tone switch
        {
            ClariTone.Worried => MascotMood.Worried,
            ClariTone.Pointing => MascotMood.Pointing,
            ClariTone.Celebrating => MascotMood.Celebrating,
            ClariTone.Searching => MascotMood.Searching,
            _ => MascotMood.Happy,
        };

        for (var i = 0; i < reply.Messages.Count; i++)
        {
            var text = reply.Messages[i];
            IsTyping = true;
            await Task.Delay(Math.Clamp(300 + (text.Length * 10), ShortestPause, LongestPause));
            IsTyping = false;
            var last = i == reply.Messages.Count - 1;
            Add(new ChatMessage(true, text, last ? reply.Actions : null));
        }

        if (!IsOpen)
        {
            HasUnread = true;
        }
    }

    private void ClearActions()
    {
        foreach (var message in Messages)
        {
            if (message.HasActions)
            {
                message.Actions = [];
            }
        }
    }

    private void Add(ChatMessage message)
    {
        Messages.Add(message);
        MessageAdded?.Invoke(this, EventArgs.Empty);
    }
}
