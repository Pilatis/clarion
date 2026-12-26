namespace Clarion.Core.Drivers;

/// <summary>Nomes em português das classes de dispositivo do Windows e quais aparecem na visão principal.</summary>
public static class DriverClasses
{
    private static readonly Dictionary<string, (string Name, bool Main, int Order)> s_classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DISPLAY"] = ("Placa de vídeo", true, 0),
        ["NET"] = ("Rede e Wi-Fi", true, 1),
        ["MEDIA"] = ("Som", true, 2),
        ["BLUETOOTH"] = ("Bluetooth", true, 3),
        ["CAMERA"] = ("Câmera", true, 4),
        ["IMAGE"] = ("Câmera e scanner", true, 4),
        ["MONITOR"] = ("Monitor", true, 5),
        ["PRINTER"] = ("Impressora", true, 6),
        ["HIDCLASS"] = ("Teclado, mouse e controles", true, 7),
        ["KEYBOARD"] = ("Teclado", true, 7),
        ["MOUSE"] = ("Mouse e touchpad", true, 7),
        ["BIOMETRIC"] = ("Biometria", true, 8),
        ["DISKDRIVE"] = ("Disco", true, 9),
        ["SCSIADAPTER"] = ("Controladora de disco", true, 9),
        ["HDC"] = ("Controladora de disco", true, 9),
        ["USB"] = ("USB", true, 10),
        ["SYSTEM"] = ("Sistema e chipset", false, 11),
        ["PROCESSOR"] = ("Processador", false, 12),
        ["BATTERY"] = ("Bateria", false, 13),
        ["FIRMWARE"] = ("Firmware (BIOS)", true, 14),
        ["SOFTWAREDEVICE"] = ("Dispositivo de software", false, 20),
        ["SOFTWARECOMPONENT"] = ("Componente de software", false, 20),
        ["AUDIOENDPOINT"] = ("Saída e entrada de som", false, 20),
        ["VOLUME"] = ("Volume de disco", false, 20),
        ["VOLUMESNAPSHOT"] = ("Cópia de sombra", false, 20),
        ["COMPUTER"] = ("Computador", false, 20),
        ["PRINTQUEUE"] = ("Fila de impressão", false, 20),
        ["WPD"] = ("Celular e dispositivos portáteis", true, 15),
        ["SMARTCARDREADER"] = ("Leitor de cartão", true, 15),
        ["SECURITYDEVICES"] = ("Segurança (TPM)", false, 16),
        ["EXTENSION"] = ("Extensão de driver", false, 20),
    };

    public static string Key(string? deviceClass) => string.IsNullOrWhiteSpace(deviceClass) ? "OTHER" : deviceClass.Trim().ToUpperInvariant();

    public static string Name(string? deviceClass) =>
        s_classes.TryGetValue(Key(deviceClass), out var info) ? info.Name : "Outros";

    public static bool IsMain(string? deviceClass) => s_classes.TryGetValue(Key(deviceClass), out var info) && info.Main;

    /// <summary>Ordem dos filtros: vídeo, rede, som... e o resto por último.</summary>
    public static int Order(string? deviceClass) => s_classes.TryGetValue(Key(deviceClass), out var info) ? info.Order : 30;
}
