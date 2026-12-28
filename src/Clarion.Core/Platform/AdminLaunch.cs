using System.Security;
using System.Text.RegularExpressions;
using Clarion.Core.IO;

namespace Clarion.Core.Platform;

/// <summary>
/// Regras para o Clarion abrir sempre como administrador sem perguntar toda vez.
///
/// Como funciona: na primeira abertura o Windows pergunta uma vez (UAC). Já como administrador,
/// o Clarion registra uma tarefa no Agendador de Tarefas com "executar com privilégios mais altos".
/// Nas próximas aberturas, o atalho comum inicia essa tarefa e o Windows não pergunta de novo.
///
/// Segurança: a tarefa só é criada quando o Clarion.exe está numa pasta que só administradores
/// conseguem alterar (Arquivos de Programas). Numa pasta do usuário, qualquer programa poderia
/// trocar o .exe e ganhar administrador sem pergunta; nesse caso o Windows continua perguntando.
/// </summary>
public static partial class AdminLaunch
{
    /// <summary>Tarefa que abre o Clarion como administrador quando alguém abre o atalho.</summary>
    public const string OpenTaskName = "Clarion - abrir como administrador";

    /// <summary>
    /// Tarefa que abre o Clarion na bandeja quando a pessoa entra no Windows. Quem a chama é o
    /// Clarion aberto pela chave Run, para aparecer na lista de inicialização do Windows.
    /// </summary>
    public const string LogonTaskName = "Clarion - iniciar com o Windows";

    /// <summary>Argumento usado pela tarefa de início com o Windows.</summary>
    public const string MinimizedArgument = "--minimized";

    /// <summary>Argumento para abrir sem pedir administrador (se a pessoa recusou ou para testes).</summary>
    public const string NoElevateArgument = "--sem-admin";

    /// <summary>
    /// O executável está numa pasta que só administradores alteram? Só então vale dispensar a
    /// pergunta do Windows.
    /// </summary>
    public static bool IsProtectedLocation(string exePath, IEnumerable<string> protectedRoots)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(protectedRoots);
        return protectedRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Any(r => PathGuard.IsWithin(r, exePath));
    }

    /// <summary>
    /// XML de uma tarefa do Agendador que roda o Clarion como administrador para o usuário atual.
    /// Sem limite de tempo (o padrão do Windows fecharia o app depois de 3 dias), funciona na
    /// bateria e com prioridade normal (o padrão das tarefas deixaria o app mais lento).
    /// </summary>
    /// <param name="command">Caminho do Clarion.exe.</param>
    /// <param name="arguments">Argumentos (pode ser vazio).</param>
    /// <param name="userId">Usuário (SID ou DOMÍNIO\nome).</param>
    /// <param name="atLogon">true para abrir ao entrar no Windows; false para só abrir quando chamada.</param>
    public static string TaskXml(string command, string arguments, string userId, bool atLogon)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(userId);
        var folder = PathGuard.ParentOf(command) ?? string.Empty;
        var trigger = atLogon
            ? $"""
                <Triggers>
                  <LogonTrigger>
                    <Enabled>true</Enabled>
                    <UserId>{Escape(userId)}</UserId>
                    <Delay>PT15S</Delay>
                  </LogonTrigger>
                </Triggers>
              """
            : "  <Triggers />";
        var description = atLogon
            ? "Abre o Clarion na bandeja quando você entra no Windows, já com permissão de administrador."
            : arguments == MinimizedArgument
            ? "Abre o Clarion na bandeja, com permissão de administrador, quando o Windows inicia o Clarion."
            : "Abre o Clarion com permissão de administrador sem o Windows perguntar toda vez. Só roda quando você abre o Clarion.";
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Clarion</Author>
                <Description>{Escape(description)}</Description>
              </RegistrationInfo>
            {trigger}
              <Principals>
                <Principal id="Author">
                  <UserId>{Escape(userId)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>false</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{Escape(command)}"</Command>
                  <Arguments>{Escape(arguments ?? string.Empty)}</Arguments>
                  <WorkingDirectory>{Escape(folder)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    /// <summary>Caminho do programa que uma tarefa abre, lido do XML dela (sem aspas).</summary>
    public static string? CommandOf(string? taskXml)
    {
        if (string.IsNullOrEmpty(taskXml))
        {
            return null;
        }

        var match = CommandPattern().Match(taskXml);
        if (!match.Success)
        {
            return null;
        }

        var value = System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim().Trim('"');
        return value.Length == 0 ? null : value;
    }

    /// <summary>A tarefa abre exatamente este Clarion (e não uma instalação antiga em outra pasta)?</summary>
    public static bool PointsTo(string? taskXml, string exePath) =>
        CommandOf(taskXml) is { } command && string.Equals(PathGuard.Normalize(command), PathGuard.Normalize(exePath), StringComparison.OrdinalIgnoreCase);

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;

    [GeneratedRegex(@"<Command>(.*?)</Command>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CommandPattern();
}
