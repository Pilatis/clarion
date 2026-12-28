using Clarion.Core.IO;

namespace Clarion.Core.Network;

/// <summary>O histórico da conexão. Medições soltas podem esperar para ir ao disco; ajustes e quedas, não.</summary>
public sealed class ConnectionStore(string path) : JsonFileStore<ConnectionHistory>(path);
