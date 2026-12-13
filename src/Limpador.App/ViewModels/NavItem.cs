using CommunityToolkit.Mvvm.ComponentModel;

namespace Limpador.App.ViewModels;

/// <summary>Um item da barra lateral.</summary>
public sealed record NavItem(string Key, string Title, string Glyph, ObservableObject Page);
