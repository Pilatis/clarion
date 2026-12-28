using Clarion.Core.IO;

namespace Clarion.Core.Hardware;

/// <summary>Guarda o histórico da Saúde do PC.</summary>
public sealed class HardwareStore(string path) : JsonFileStore<HardwareHistory>(path);
