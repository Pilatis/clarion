using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;

namespace Clarion.App.ViewModels;

/// <summary>Um passo do tour: onde a Clari vai, o que ela fala e com que cara.</summary>
/// <param name="Target">Chave do elemento destacado (<see cref="Tour.Key"/>); nulo para um passo no meio da tela.</param>
/// <param name="Page">Página que precisa estar aberta para o elemento aparecer.</param>
public sealed record TourStep(string? Target, string? Page, string Title, string Text, MascotMood Mood);

/// <summary>Um pontinho do indicador de passos.</summary>
public sealed record TourDot(bool IsCurrent, bool IsDone);

/// <summary>
/// O tour de boas-vindas apresentado pela Clari. Abre sozinho na primeira vez e pode ser visto de
/// novo pelo botão de ajuda, pela busca (Ctrl+K) ou nas Configurações. A animação fica na tela
/// (<c>TourOverlay</c>); aqui ficam só o roteiro e a navegação entre passos.
/// </summary>
public sealed partial class TourViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly Action<string> _navigate;
    private readonly Func<Task> _analyze;

    public TourViewModel(SettingsService settings, Action<string> navigate, Func<Task> analyze)
    {
        _settings = settings;
        _navigate = navigate;
        _analyze = analyze;
    }

    public IReadOnlyList<TourStep> Steps { get; } =
    [
        new(null, "inicio", "Oi, eu sou a Clari!",
            "Vou cuidar do seu PC junto com você: tirar o lixo, deixar a memória leve e mostrar o que está ocupando espaço. Quer que eu mostre onde fica cada coisa? Leva menos de um minuto.",
            MascotMood.Happy),
        new("menu", "inicio", "Estas são as páginas",
            "Aqui ficam o Início, a Proteção, a Limpeza, a Memória, a Conexão, as Ferramentas e a Análise. Passe o mouse em Ferramentas para abrir direto saúde do PC, arquivos pesados, duplicados, programas, processos, inicialização ou drivers.",
            MascotMood.Pointing),
        new("saude", "inicio", "O índice de saúde",
            "Esse número junta a saúde dos discos, o espaço livre, a memória, a proteção e o lixo encontrado. Quanto mais perto de 100, melhor. Repara que eu mudo de cara conforme ele: fico preocupada quando cai.",
            MascotMood.Pointing),
        new("protecao", "inicio", "Proteção",
            "Aqui aparece se o antivírus está ligado e em dia. Na página Proteção tem o resto: o que eu quero te perguntar, a quarentena e o histórico. Quem acha vírus é o Defender, do próprio Windows.",
            MascotMood.Guarding),
        new("numeros", "inicio", "Tudo num olhar",
            "Espaço livre, memória e quanto dá para liberar, sempre atualizados. É o resumo do que importa agora.",
            MascotMood.Pointing),
        new("limpeza", "limpeza", "Limpeza sem susto",
            "Aqui eu procuro arquivos temporários, caches dos navegadores e a Lixeira. Você vê a lista, escolhe o que sai e confirma. Nada é apagado sem o seu sim.",
            MascotMood.Searching),
        new("memoria", "memoria", "Memória sempre leve",
            "O uso de memória em tempo real. Se passar do limite que você escolher, eu libero sozinha, sem fechar nenhum programa. Ctrl+M libera na hora.",
            MascotMood.Pointing),
        new("conexao", "conexao", "Conexão sob controle",
            "Eu testo o caminho do PC até a internet, mostro onde ela trava e guardo o histórico das quedas. Se der para melhorar o Wi-Fi, é um botão.",
            MascotMood.Pointing),
        new("ferramentas", "ferramentas", "Ferramentas",
            "Tudo que cuida das peças, do disco, dos programas e do Windows fica reunido aqui. Em Saúde do PC eu mostro cada peça e aviso antes de um disco parar. Dentro de cada ferramenta, a barra no topo troca entre elas.",
            MascotMood.Pointing),
        new("arquivos", "arquivos", "Arquivos pesados",
            "Escolha um disco e eu procuro os arquivos que mais ocupam espaço, com um mapa das pastas. Eles só vão para a Lixeira se você marcar, então dá para desfazer.",
            MascotMood.Searching),
        new("busca", null, "Atalho para tudo",
            "Aqui em cima fica a busca: digite o que quer fazer e eu levo você até lá. Ctrl+K abre de qualquer tela, e Ctrl+L faz uma limpeza rápida.",
            MascotMood.Pointing),
        new("memoria-mini", null, "De olho o tempo todo",
            "Aqui embaixo fica a memória ao vivo. Quando você fecha a janela, eu continuo na bandeja do Windows, perto do relógio.",
            MascotMood.Pointing),
        new("ajuda", null, "Quando precisar",
            "Se quiser ver este tour de novo, é só clicar aqui. Eu volto rapidinho.",
            MascotMood.Pointing),
        new(null, "inicio", "Tudo pronto!",
            "Agora é com você. Que tal começar com uma análise na Limpeza? Eu só leio os arquivos, você decide o resto.",
            MascotMood.Celebrating),
    ];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(IsFirst), nameof(IsLast), nameof(NextText), nameof(SkipText), nameof(CanGoBack), nameof(StepText))]
    public partial int Index { get; set; }

    /// <summary>Sobe a cada passo mostrado; a tela usa a mudança para animar.</summary>
    [ObservableProperty]
    public partial int Version { get; set; }

    public ObservableCollection<TourDot> Dots { get; } = [];

    public TourStep Current => Steps[Math.Clamp(Index, 0, Steps.Count - 1)];

    public bool IsFirst => Index == 0;

    public bool IsLast => Index == Steps.Count - 1;

    public bool CanGoBack => Index > 1 && !IsLast;

    public string NextText => IsFirst ? "Mostrar o app" : IsLast ? "Analisar agora" : Index == Steps.Count - 2 ? "Concluir" : "Próximo";

    public string SkipText => IsFirst ? "Agora não" : IsLast ? "Fechar" : "Pular tour";

    public string StepText => IsFirst || IsLast ? string.Empty : $"{Index} de {Steps.Count - 2}";

    [RelayCommand]
    public void Start() => Show(0, open: true);

    [RelayCommand]
    private async Task NextAsync()
    {
        if (IsLast)
        {
            Close();
            await _analyze();
            return;
        }

        Show(Index + 1);
    }

    [RelayCommand]
    private void Back()
    {
        if (Index > 0)
        {
            Show(Index - 1);
        }
    }

    /// <summary>Fecha o tour. No primeiro passo vira "Agora não"; no último, "Fechar".</summary>
    [RelayCommand]
    public void Close()
    {
        IsOpen = false;
        if (!_settings.Current.TourSeen)
        {
            _settings.Update(s => s with { TourSeen = true });
        }
    }

    private void Show(int index, bool open = false)
    {
        var step = Steps[index];
        if (step.Page is { } page)
        {
            _navigate(page);
        }

        Index = index;
        Dots.Clear();
        for (var i = 1; i < Steps.Count - 1; i++)
        {
            Dots.Add(new TourDot(i == index, i < index));
        }

        if (open)
        {
            IsOpen = true;
        }

        Version++;
    }
}
