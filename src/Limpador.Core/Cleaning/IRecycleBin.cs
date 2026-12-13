namespace Limpador.Core.Cleaning;

/// <summary>Tamanho e quantidade de itens na Lixeira.</summary>
public readonly record struct RecycleBinInfo(long SizeBytes, long ItemCount);

/// <summary>Acesso à Lixeira do Windows.</summary>
public interface IRecycleBin
{
    RecycleBinInfo Query();

    /// <summary>Esvazia a Lixeira de todas as unidades. Retorna true se deu certo.</summary>
    bool Empty();
}
