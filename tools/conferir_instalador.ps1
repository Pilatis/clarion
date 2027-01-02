# Instala o Clarion, atualiza por cima com ele aberto e confere que ficou inteiro.
# Só para o Windows descartável do GitHub Actions.
param([Parameter(Mandatory)] [string] $Setup)

$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:ProgramFiles 'Clarion'
$exe = Join-Path $folder 'Clarion.exe'

function Install([string] $what) {
    $installer = Start-Process $Setup -ArgumentList '--atualizar' -PassThru
    if (-not $installer.WaitForExit(240000)) { $installer.Kill(); throw "$what`: o instalador não terminou" }
    Start-Sleep 12
    $app = Get-Process Clarion -ErrorAction SilentlyContinue
    if (-not $app) { throw "$what`: o Clarion não abriu depois" }
    if ($app.Path -ne $exe) { throw "$what`: abriu de $($app.Path)" }
    foreach ($name in 'Clarion.exe', 'Desinstalar Clarion.exe') {
        if (-not (Test-Path (Join-Path $folder $name))) { throw "$what`: faltou $name" }
    }
    foreach ($ending in '.novo', '.antigo') {
        if (Test-Path "$folder$ending") { throw "$what`: sobrou $folder$ending" }
    }
    Write-Host "$what`: versão $($app.MainModule.FileVersionInfo.ProductVersion), $((Get-ChildItem $folder -Recurse -File).Count) arquivos"
}

Install 'Instalação nova'
'resto da versão antiga' | Set-Content (Join-Path $folder 'sobra.dll')
Install 'Atualização com o app aberto'
if (Test-Path (Join-Path $folder 'sobra.dll')) { throw 'A atualização deixou arquivo da versão antiga' }

# Um arquivo preso por outro programa: a versão instalada precisa continuar funcionando.
Get-Process Clarion | Stop-Process -Force
Start-Sleep 2
$before = (Get-ChildItem $folder -Recurse -File).Count
$lock = [IO.File]::Open((Join-Path $folder 'Clarion.dll'), 'Open', 'Read', 'None')
$installer = Start-Process $Setup -ArgumentList '--atualizar' -PassThru
Start-Sleep 60
$installer | Stop-Process -Force
$lock.Dispose()
$after = (Get-ChildItem $folder -Recurse -File).Count
if ($after -ne $before) { throw "A atualização que falhou mudou a pasta: $before arquivos antes, $after depois" }
$app = Start-Process $exe -ArgumentList '--minimized' -PassThru
Start-Sleep 10
if ($app.HasExited) { throw 'A versão antiga parou de abrir depois da atualização que falhou' }
$app.Kill()
Write-Host 'A atualização que falhou deixou a versão antiga inteira.'
