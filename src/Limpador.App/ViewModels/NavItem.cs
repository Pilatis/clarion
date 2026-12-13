using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

/// <summary>Um item do trilho lateral. <see cref="IsFooter"/> manda o item para o pé do trilho.</summary>
public sealed record NavItem(string Key, string Title, string Glyph, ObservableObject Page, bool IsFooter = false);
