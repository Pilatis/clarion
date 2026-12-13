using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Limpador.App.Services;

/// <summary>
/// Ícone na bandeja que mostra o uso de memória em porcentagem, como um mostrador.
/// </summary>
public sealed partial class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private Drawing.Icon? _currentIcon;
    private int _lastPercent = -1;
    private bool _lastDark;
    private Action? _balloonAction;

    public TrayService()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Limpador", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Liberar memória agora", null, (_, _) => CleanMemoryRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Limpeza rápida...", null, (_, _) => QuickCleanRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Buscar comando (Ctrl+K)", null, (_, _) => PaletteRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon = new Forms.NotifyIcon
        {
            Text = "Limpador",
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
        Update(0, dark: true);
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? CleanMemoryRequested;

    /// <summary>Abre o app, analisa e mostra a confirmação com a lista do que sai.</summary>
    public event EventHandler? QuickCleanRequested;

    public event EventHandler? PaletteRequested;

    public event EventHandler? ExitRequested;

    public void Show() => _icon.Visible = true;

    public void Hide() => _icon.Visible = false;

    /// <summary>Atualiza o número do ícone e o texto ao passar o mouse.</summary>
    public void Update(double usedPercent, bool dark, string? tooltip = null)
    {
        var percent = (int)Math.Round(Math.Clamp(usedPercent, 0, 99));
        if (tooltip is not null)
        {
            // O texto da bandeja aceita no máximo 127 caracteres.
            _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        }

        if (percent == _lastPercent && dark == _lastDark)
        {
            return;
        }

        _lastPercent = percent;
        _lastDark = dark;
        var previous = _currentIcon;
        _currentIcon = DrawIcon(percent, dark);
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

    private static Drawing.Icon DrawIcon(int percent, bool dark)
    {
        const int size = 32;
        var accent = percent >= 85
            ? Drawing.Color.FromArgb(0xF8, 0x71, 0x71)
            : percent >= 70 ? Drawing.Color.FromArgb(0xFB, 0xBF, 0x24) : Drawing.Color.FromArgb(0x2D, 0xD4, 0xBF);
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
    }
}
