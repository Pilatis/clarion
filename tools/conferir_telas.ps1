# Abre o Clarion de verdade, passa por todas as telas e confere que nenhuma deu erro.
# Um nome de ícone ou um vínculo errado no XAML compila e só quebra com a tela aberta: é isto que
# este roteiro pega. Também mede quanto o app gasta parado na bandeja, onde ele fica o dia todo.
#
# Feito para o Windows descartável do GitHub Actions: fecha o Clarion e apaga o registro de erros.
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $Output,
    [double] $MaxIdleCpu = 3
)

$ErrorActionPreference = 'Stop'
$pages = 'inicio', 'protecao', 'limpeza', 'memoria', 'conexao', 'ferramentas', 'analise', 'configuracoes',
    'saude', 'arquivos', 'duplicados', 'programas', 'processos', 'inicializacao', 'drivers', 'lento'
$log = Join-Path $env:LOCALAPPDATA 'Clarion\erros.log'
$problems = [System.Collections.Generic.List[string]]::new()
$null = New-Item -ItemType Directory -Force $Output
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -Namespace Win -Name Api -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsWindowVisible(System.IntPtr window);
'@
$null = [Win.Api]::SetProcessDPIAware()
try { Set-DisplayResolution -Width 1600 -Height 1000 -Force *> $null } catch { Write-Host "Resolução padrão: $_" }

function Save-Screen([string] $name) {
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $image = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($image)
    $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $image.Save((Join-Path $Output "$name.png"))
    $graphics.Dispose(); $image.Dispose()
}

function Start-Clarion([string[]] $arguments) {
    if ($arguments) { Start-Process $Exe -ArgumentList $arguments -PassThru } else { Start-Process $Exe -PassThru }
}

function Stop-Clarion($process) {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}

function Read-Errors([string] $where) {
    if (Test-Path $log) {
        $text = Get-Content $log -Raw
        $problems.Add("$where registrou erro:`n$text")
        Remove-Item $log
    }
}

# Processador gasto, em porcentagem de um núcleo.
function Measure-Cpu($process, [int] $seconds) {
    $process.Refresh(); $before = $process.TotalProcessorTime
    Start-Sleep $seconds
    $process.Refresh()
    [math]::Round(100 * ($process.TotalProcessorTime - $before).TotalSeconds / $seconds, 2)
}

Remove-Item $log -ErrorAction SilentlyContinue
foreach ($page in $pages) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Clarion '--page', $page
    while (-not $process.HasExited -and $process.MainWindowHandle -eq 0 -and $clock.Elapsed.TotalSeconds -lt 40) {
        Start-Sleep -Milliseconds 100; $process.Refresh()
    }
    $opened = $clock.ElapsedMilliseconds
    Start-Sleep 7
    if ($process.HasExited) { $problems.Add("A tela $page fechou o app (código $($process.ExitCode))") }
    elseif ($process.MainWindowHandle -eq 0) { $problems.Add("A tela $page não abriu a janela") }
    else {
        Save-Screen $page
        Write-Host ("{0,-14} abriu em {1,5} ms, {2,4:N0} MB" -f $page, $opened, ($process.WorkingSet64 / 1MB))
    }
    Read-Errors "A tela $page"
    Stop-Clarion $process
}

# Parado: direto na bandeja, e depois de abrir uma tela com leituras ao vivo e fechar a janela.
$process = Start-Clarion '--minimized'
Start-Sleep 60
$tray = Measure-Cpu $process 60
Write-Host "Na bandeja: $tray% de um núcleo, $([math]::Round($process.WorkingSet64 / 1MB)) MB"
Read-Errors 'Na bandeja, o app'
Stop-Clarion $process

foreach ($page in 'inicio', 'processos', 'conexao') {
    $process = Start-Clarion '--page', $page
    Start-Sleep 25
    $open = Measure-Cpu $process 20
    $window = $process.MainWindowHandle
    $null = $process.CloseMainWindow()
    Start-Sleep 15
    if ($process.HasExited) { $problems.Add("Fechar a janela em $page encerrou o app"); continue }
    if ([Win.Api]::IsWindowVisible($window)) { $problems.Add("A janela de $page continuou aberta") }
    $hidden = Measure-Cpu $process 40
    Write-Host "$page`: $open% com a janela aberta, $hidden% depois de fechar para a bandeja"
    if ($hidden -gt $MaxIdleCpu) { $problems.Add("$page gasta $hidden% de um núcleo escondida (limite $MaxIdleCpu%)") }
    Read-Errors "$page na bandeja"
    Stop-Clarion $process
}
if ($tray -gt $MaxIdleCpu) { $problems.Add("Na bandeja o app gasta $tray% de um núcleo (limite $MaxIdleCpu%)") }

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "::error::$($_ -replace "`r?`n", '%0A')" }
    exit 1
}
Write-Host "As $($pages.Count) telas abriram sem erro."
