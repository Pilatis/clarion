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
/// O chat com a Clari. Não tem IA por trás: a <see cref="ClariBrain"/> reconhece o assunto e
/// responde com frases prontas e ações claras. Para parecer uma conversa, ela "digita" antes de
/// cada fala, num tempo proporcional ao tamanho do texto.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject
{
    private readonly ClariBrain _brain = new();
    private readonly Func<ChatContext> _context;
    private readonly Func<string, Task> _run;
    private bool _started;

    public ChatViewModel(Func<ChatContext> context, Func<string, Task> run)
    {
        _context = context;
        _run = run;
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
            if (!_started)
            {
                _started = true;
                await SayAsync(_brain.Welcome(_context()));
            }
        }
    }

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
        await SayAsync(_brain.Reply(text, _context()));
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
        if (action.CommandId.StartsWith("chat:", StringComparison.Ordinal))
        {
            await SayAsync(_brain.Topic(action.CommandId[5..], _context()));
            return;
        }

        // Uma ação do app: ela confirma, executa e depois comenta o resultado
        await SayAsync(new ChatReply([Starting(action.CommandId)], [], ClariTone.Pointing));
        await _run(action.CommandId);
        var done = Finished(action.CommandId);
        if (done is not null)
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
        "tema" => "Trocando o tema!",
        "tour" => "Vamos lá! Vou te mostrar cada parte do app.",
        _ when id.StartsWith("ir:", StringComparison.Ordinal) => "Abrindo para você!",
        _ => "Feito!",
    };

    private string? Finished(string id) => id switch
    {
        "liberar-memoria" => $"Pronto! A memória está em {_context().MemoryPercent:0}% agora.",
        "limpeza-rapida" or "analisar-lixo" => "Terminei por aqui. Os detalhes estão na página de Limpeza.",
        _ => null,
    };

    private async Task SayAsync(ChatReply reply)
    {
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
            await Task.Delay(Math.Clamp(350 + (text.Length * 14), 500, 1500));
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
