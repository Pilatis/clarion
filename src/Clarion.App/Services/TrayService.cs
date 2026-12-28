using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Clarion.App.Services;

/// <summary>
/// Ícone do Clarion na bandeja. Mostra a logo, com um ponto amarelo ou vermelho quando a memória
/// fica alta; opcionalmente, a porcentagem de memória no lugar da logo, como um mostrador.
/// </summary>
public sealed partial class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private Drawing.Icon? _currentIcon;
    private int _lastPercent = -1;
    private bool _lastDark;
    private bool _lastShowsMemory;
    private Drawing.Bitmap? _logo;
    private Action? _balloonAction;

    public TrayService()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Clarion", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Liberar memória agora", null, (_, _) => CleanMemoryRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Limpeza rápida...", null, (_, _) => QuickCleanRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Buscar comando (Ctrl+K)", null, (_, _) => PaletteRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon = new Forms.NotifyIcon
        {
            Text = "Clarion",
            ContextMenuStrip = menu,
            Visible = false,
        };
        _icon.BalloonTipClicked += (_, _) =>
        {
            var action = _balloonAction;
            _balloonAction = null;
            action?.Invoke();
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        Update(0, dark: true, showsMemory: false);
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? CleanMemoryRequested;

    /// <summary>Abre o app, analisa e mostra a confirmação com a lista do que sai.</summary>
    public event EventHandler? QuickCleanRequested;

    public event EventHandler? PaletteRequested;

    public event EventHandler? ExitRequested;

    public void Show() => _icon.Visible = true;

    public void Hide() => _icon.Visible = false;

    /// <summary>Troca entre a logo e a porcentagem de memória, sem esperar a próxima medição.</summary>
    public void SetShowsMemory(bool showsMemory) => Update(Math.Max(_lastPercent, 0), _lastDark, showsMemory);

    /// <summary>Atualiza o ícone e o texto ao passar o mouse.</summary>
    public void Update(double usedPercent, bool dark, bool showsMemory, string? tooltip = null)
    {
        var percent = (int)Math.Round(Math.Clamp(usedPercent, 0, 99));
        if (tooltip is not null)
        {
            // O texto da bandeja aceita no máximo 127 caracteres.
            _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        }

        if (!showsMemory && !_lastShowsMemory && _lastPercent >= 0 && Level(percent) == Level(_lastPercent))
        {
            _lastPercent = percent;
            return; // a logo só muda quando o nível da memória muda
        }

        if (percent == _lastPercent && dark == _lastDark && showsMemory == _lastShowsMemory)
        {
            return;
        }

        _lastPercent = percent;
        _lastDark = dark;
        _lastShowsMemory = showsMemory;
        var previous = _currentIcon;
        _currentIcon = showsMemory ? DrawIcon(percent, dark) : DrawLogo(percent);
        _icon.Icon = _currentIcon;
        if (previous is not null)
        {
            DestroyIcon(previous.Handle);
            previous.Dispose();
        }
    }

    /// <summary>Mostra uma notificação do Windows. <paramref name="onClick"/> roda se a pessoa clicar nela.</summary>
    public void Notify(string title, string message, Action? onClick = null)
    {
        _balloonAction = onClick;
        _icon.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.None);
    }

    /// <summary>0 normal, 1 alta (70% ou mais), 2 muito alta (85% ou mais).</summary>
    private static int Level(int percent) => percent >= 85 ? 2 : percent >= 70 ? 1 : 0;

    private static Drawing.Color LevelColor(int percent) => Level(percent) switch
    {
        2 => Drawing.Color.FromArgb(0xF8, 0x71, 0x71),
        1 => Drawing.Color.FromArgb(0xFB, 0xBF, 0x24),
        _ => Drawing.Color.FromArgb(0x2D, 0xD4, 0xBF),
    };

    /// <summary>A logo do Clarion, com um ponto de aviso no canto quando a memória está alta.</summary>
    private Drawing.Icon DrawLogo(int percent)
    {
        const int size = 32;
        _logo ??= LoadLogo(size);
        using var bitmap = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.Clear(Drawing.Color.Transparent);
            if (_logo is not null)
            {
                g.DrawImage(_logo, 0, 0, size, size);
            }

            if (Level(percent) > 0)
            {
                using var ring = new Drawing.SolidBrush(Drawing.Color.FromArgb(0x07, 0x08, 0x0C));
                using var dot = new Drawing.SolidBrush(LevelColor(percent));
                g.FillEllipse(ring, 18, 18, 14, 14);
                g.FillEllipse(dot, 20, 20, 10, 10);
            }
        }

        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    private static Drawing.Bitmap? LoadLogo(int size)
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Clarion;component/Assets/Clarion.ico"));
        if (resource is null)
        {
            return null;
        }

        using var stream = resource.Stream;
        using var icon = new Drawing.Icon(stream, size, size);
        return icon.ToBitmap();
    }

    private static Drawing.Icon DrawIcon(int percent, bool dark)
    {
        const int size = 32;
        var accent = LevelColor(percent);
        var text = dark ? Drawing.Color.White : Drawing.Color.FromArgb(0x0F, 0x17, 0x2A);

        using var bitmap = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Drawing.Color.Transparent);

            // Barra de nível na parte de baixo.
            using var track = new Drawing.SolidBrush(Drawing.Color.FromArgb(70, text));
            using var fill = new Drawing.SolidBrush(accent);
            g.FillRectangle(track, 2, 27, size - 4, 4);
            g.FillRectangle(fill, 2, 27, (size - 4) * percent / 100, 4);

            using var font = new Drawing.Font("Segoe UI", 15, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var brush = new Drawing.SolidBrush(text);
            using var format = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center };
            g.DrawString(percent.ToString(System.Globalization.CultureInfo.InvariantCulture), font, brush, new Drawing.RectangleF(0, -2, size, 28), format);
        }

        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_currentIcon is not null)
        {
            DestroyIcon(_currentIcon.Handle);
            _currentIcon.Dispose();
        }

        _logo?.Dispose();
    }
}
