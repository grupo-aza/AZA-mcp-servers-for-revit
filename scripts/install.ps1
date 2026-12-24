<#
.SYNOPSIS
    Instala ou atualiza o AZAMCP para o usuário atual do Windows, sem pedir administrador.
.DESCRIPTION
    Baixa a versão publicada no GitHub, confere os arquivos, instala o plugin em cada Revit encontrado e deixa o
    servidor MCP em %LOCALAPPDATA%\Programs\AZAMCP. Não altera a configuração de nenhum programa de IA: no fim,
    mostra o caminho do servidor para registrar. Para remover tudo, use uninstall.ps1.
    Saída: 0 instalado, 1 erro (nada fica pela metade), 2 o Revit está aberto.
.PARAMETER RevitYear
    Anos do Revit, separados por vírgula, como 2024,2025. Sem isso, todos os que forem encontrados.
.PARAMETER Version
    Versão a instalar, como v2.0.0. Sem isso, a mais nova; versão de teste só se não houver outra.
.PARAMETER Source
    Pasta com os arquivos da versão já baixados, para instalar sem internet.
#>
param(
    [string]$RevitYear,
    [string]$Version,
    [string]$Source
)

# Runs on Windows PowerShell 5.1, which every Windows has. Keep the BOM: without it, 5.1 garbles the accents.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # The progress bar makes downloads in 5.1 many times slower.
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
try { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { Write-Verbose 'No console.' }

$repo = 'grupo-aza/AZA-mcp-servers-for-revit'
$supportedYears = 2020..2026
$commandSet = 'RevitMCPCommandSet'
$programDir = Join-Path $env:LOCALAPPDATA 'Programs\AZAMCP'
$server = Join-Path $programDir 'azamcp-server.exe'
$addinsRoot = Join-Path $env:APPDATA 'Autodesk\Revit\Addins'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AZAMCP'

function Find-RevitYears {
    $years = @($supportedYears | Where-Object { Test-Path (Join-Path $env:ProgramFiles "Autodesk\Revit $_\Revit.exe") })

    # Revit may be on another drive; Windows' list of programs still has it.
    $keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    $names = @(Get-ItemProperty $keys -ErrorAction SilentlyContinue | ForEach-Object { $_.DisplayName })
    $years += @($supportedYears | Where-Object { $names -match "^(Autodesk )?Revit $_$" })
    $years | Sort-Object -Unique
}

function Get-Release {
    # Assigned before filtering: in 5.1 the reply is one array object, which a pipeline would not unroll.
    $releases = Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=50" -Headers @{ 'User-Agent' = 'AZAMCP-installer' }
    $releases = @($releases | Where-Object { -not $_.draft -and $_.assets })
    if ($Version) {
        $release = $releases | Where-Object { $_.tag_name -eq $Version -or $_.tag_name -eq "v$Version" } | Select-Object -First 1
        if (-not $release) { throw "A versão $Version não existe. Publicadas: $(($releases | ForEach-Object { $_.tag_name }) -join ', ')" }
        return $release
    }

    $release = $releases | Where-Object { -not $_.prerelease } | Select-Object -First 1
    if (-not $release) { $release = $releases | Select-Object -First 1 }
    if (-not $release) { throw "Ainda não há versão publicada em https://github.com/$repo/releases" }
    return $release
}

function Save-ReleaseAsset($release, $pattern, $folder) {
    $asset = $release.assets | Where-Object { $_.name -like $pattern } | Select-Object -First 1
    if (-not $asset) { throw "A versão $($release.tag_name) não tem o arquivo $pattern." }

    Write-Host "Baixando $($asset.name) ($([math]::Round($asset.size / 1MB)) MB)..."
    $file = Join-Path $folder $asset.name
    Invoke-WebRequest $asset.browser_download_url -OutFile $file -UseBasicParsing
    $hash = 'sha256:' + (Get-FileHash $file -Algorithm SHA256).Hash
    if ($hash -ne $asset.digest) { throw "$($asset.name) chegou diferente do publicado. Tente de novo." }
}

function Read-Json($path) { [IO.File]::ReadAllText($path) | ConvertFrom-Json }

# Every command starts enabled, except those the user had turned off in AZAMCP > Configurações.
function Write-CommandRegistry($newPlugin, $oldPlugin, $year) {
    $manifest = Read-Json (Join-Path $newPlugin "Commands\$commandSet\command.json")
    $off = @()
    $others = @()
    $oldRegistry = Join-Path $oldPlugin 'Commands\commandRegistry.json'
    $oldManifest = Join-Path $oldPlugin "Commands\$commandSet\command.json"
    if ((Test-Path $oldRegistry) -and (Test-Path $oldManifest)) {
        $entries = @((Read-Json $oldRegistry).commands | Where-Object { $_ -and $_.enabled })
        $others = @($entries | Where-Object { $_.assemblyPath -notlike "$commandSet*" })
        $on = @($entries | Where-Object { $_.assemblyPath -like "$commandSet*" } | ForEach-Object { $_.commandName })

        # None enabled means nobody has chosen yet, not that everything was turned off.
        if ($on.Count -gt 0) {
            $off = @((Read-Json $oldManifest).commands | ForEach-Object { $_.commandName } | Where-Object { $on -notcontains $_ })
        }
    }

    $commands = @($manifest.commands | Where-Object { $off -notcontains $_.commandName } | ForEach-Object {
        [ordered]@{
            commandName            = $_.commandName
            assemblyPath           = "$commandSet\{VERSION}\$($_.assemblyPath)"
            enabled                = $true
            supportedRevitVersions = @("$year")
            developer              = $manifest.developer
            description            = $_.description
        }
    })
    $json = [ordered]@{ commands = @($commands + $others) } | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText((Join-Path $newPlugin 'Commands\commandRegistry.json'), $json)

    $kept = @($manifest.commands | Where-Object { $off -contains $_.commandName } | ForEach-Object { $_.commandName })
    if ($kept.Count -gt 0) { Write-Host "  Continuam desligados, como estavam: $($kept -join ', ')" }
}

# Files this installer replaces. The upstream project's manifest loads the same plugin, so keeping it would load it twice.
function Get-InstalledItems($year) {
    @('revit_mcp_plugin', 'AZAMCP.addin', 'mcp-servers-for-revit.addin') |
        ForEach-Object { Join-Path (Join-Path $addinsRoot "$year") $_ } | Where-Object { Test-Path $_ }
}

function Backup-Plugin($year, $backupRoot) {
    $backup = Join-Path $backupRoot "$year"
    New-Item $backup -ItemType Directory | Out-Null
    Get-InstalledItems $year | ForEach-Object { Copy-Item $_ $backup -Recurse }
}

function Install-Plugin($package, $year) {
    $addins = Join-Path $addinsRoot "$year"
    $plugin = Join-Path $addins 'revit_mcp_plugin'
    $newPlugin = Join-Path $package 'revit_mcp_plugin'
    Write-CommandRegistry $newPlugin $plugin $year

    # Command sets from others that the user added by hand.
    $oldCommands = Join-Path $plugin 'Commands'
    if (Test-Path $oldCommands) {
        Get-ChildItem $oldCommands -Directory | Where-Object { $_.Name -ne $commandSet } |
            ForEach-Object { Copy-Item $_.FullName (Join-Path $newPlugin 'Commands') -Recurse }
    }

    if (Test-Path (Join-Path $addins 'mcp-servers-for-revit.addin')) {
        Write-Host '  Substituindo o mcp-servers-for-revit, de onde o AZAMCP veio.'
    }

    New-Item $addins -ItemType Directory -Force | Out-Null
    Get-InstalledItems $year | ForEach-Object { Remove-Item $_ -Recurse -Force }
    Copy-Item $newPlugin $addins -Recurse
    Copy-Item (Join-Path $package 'AZAMCP.addin') $addins
}

function Restore-Plugin($year, $backupRoot) {
    Get-InstalledItems $year | ForEach-Object { Remove-Item $_ -Recurse -Force }
    Get-ChildItem (Join-Path $backupRoot "$year") |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $addinsRoot "$year") -Recurse }
}

function Install-Server($files) {
    New-Item $programDir -ItemType Directory -Force | Out-Null

    # An AI client may be running the old server. Windows can't overwrite it then, but can rename it.
    Get-ChildItem $programDir -Filter '*.old' | Remove-Item -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $files 'uninstall.ps1') $programDir -Force
    $old = "$server.$([guid]::NewGuid().ToString('N')).old"
    if (Test-Path $server) { Move-Item $server $old }
    try {
        Copy-Item (Join-Path $files 'azamcp-server.exe') $server
    }
    catch {
        if (Test-Path $old) { Move-Item $old $server -Force }
        throw
    }
}

# Lets the user remove AZAMCP from Windows' own list of apps.
function Register-Uninstaller($installedVersion) {
    if (-not (Test-Path 'HKCU:\Software')) { return }

    $script = Join-Path $programDir 'uninstall.ps1'
    $command = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`""
    New-Item $uninstallKey -Force | Out-Null
    @{
        DisplayName          = 'AZAMCP para Revit'
        DisplayVersion       = "$installedVersion"
        Publisher            = 'AZA'
        InstallLocation      = $programDir
        UninstallString      = "$command -Pause"
        QuietUninstallString = $command
    }.GetEnumerator() | ForEach-Object { New-ItemProperty $uninstallKey -Name $_.Key -Value $_.Value | Out-Null }
    New-ItemProperty $uninstallKey -Name NoModify -Value 1 -PropertyType DWord | Out-Null
    New-ItemProperty $uninstallKey -Name NoRepair -Value 1 -PropertyType DWord | Out-Null
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "AZAMCP-$([guid]::NewGuid().ToString('N'))"
$changed = @()
$keepTemp = $false
try {
    if ($env:OS -ne 'Windows_NT') { throw 'O AZAMCP só funciona no Windows, no mesmo PC do Revit.' }

    if (Get-Process Revit -ErrorAction SilentlyContinue) {
        Write-Host 'O Revit está aberto. Salve o trabalho, feche o Revit e rode a instalação de novo.'
        exit 2
    }

    if ($RevitYear) {
        $years = @($RevitYear -split '[,; ]+' | Where-Object { $_ } | ForEach-Object { [int]$_ })
        $unknown = @($years | Where-Object { $supportedYears -notcontains $_ })
        if ($unknown.Count -gt 0) { throw "O AZAMCP não tem versão para o Revit $($unknown -join ', '). Funciona do 2020 ao 2026." }
    }
    else {
        $years = @(Find-RevitYears)
        if ($years.Count -eq 0) {
            throw 'Nenhum Revit de 2020 a 2026 foi encontrado neste PC. Se houver um, informe o ano: -RevitYear 2025'
        }
    }

    $files = Join-Path $temp 'files'
    $backups = Join-Path $temp 'backup'
    New-Item $files, $backups -ItemType Directory | Out-Null
    if ($Source) {
        Copy-Item (Join-Path $Source '*') $files
    }
    else {
        $release = Get-Release
        Write-Host "Versão $($release.tag_name)"
        $years | ForEach-Object { Save-ReleaseAsset $release "AZAMCP-*-Revit$_.zip" $files }
        'azamcp-server.exe', 'uninstall.ps1' | ForEach-Object { Save-ReleaseAsset $release $_ $files }
    }

    # Everything is checked here, before anything on the PC changes.
    $packages = @{}
    foreach ($year in $years) {
        $zip = Get-ChildItem $files -Filter "AZAMCP-*-Revit$year.zip" | Select-Object -First 1
        if (-not $zip) { throw "Falta o arquivo do Revit $year." }
        $packages[$year] = Join-Path $temp "$year"
        Expand-Archive $zip.FullName $packages[$year]
        Get-ChildItem $packages[$year] -Recurse -File | Unblock-File
        foreach ($item in 'AZAMCP.addin', 'revit_mcp_plugin\RevitMCPPlugin.dll', "revit_mcp_plugin\Commands\$commandSet\$year\$commandSet.dll") {
            if (-not (Test-Path (Join-Path $packages[$year] $item))) { throw "O arquivo $($zip.Name) está incompleto: falta $item." }
        }
    }

    $newServer = Join-Path $files 'azamcp-server.exe'
    foreach ($item in $newServer, (Join-Path $files 'uninstall.ps1')) {
        if (-not (Test-Path $item)) { throw "Falta o arquivo $(Split-Path $item -Leaf)." }
        Unblock-File $item
    }

    $installedVersion = & $newServer --version
    if ($LASTEXITCODE -ne 0 -or -not $installedVersion) { throw 'O servidor do AZAMCP não abriu neste PC. O antivírus pode ter bloqueado.' }

    $years | ForEach-Object { Backup-Plugin $_ $backups }
    foreach ($year in $years) {
        Write-Host "Instalando no Revit $year..."
        $changed += $year
        Install-Plugin $packages[$year] $year
    }

    Install-Server $files
    try { Register-Uninstaller $installedVersion }
    catch { Write-Host "Aviso: não entrou na lista de aplicativos do Windows ($($_.Exception.Message)). Para remover, use uninstall.ps1." }

    Write-Host ''
    Write-Host "AZAMCP $installedVersion instalado no Revit $($years -join ', ')."
    Write-Host "Servidor MCP: $server"
    Write-Host ''
    Write-Host 'Falta:'
    Write-Host '1. Registrar o servidor no programa de IA. No Claude Code:'
    Write-Host "   claude mcp add --scope user azamcp -- `"$server`""
    Write-Host '2. Abrir o Revit. Se ele perguntar sobre o suplemento AZAMCP, escolher Sempre carregar.'
    Write-Host '3. No Revit, aba Complementos, painel AZAMCP: clicar em Conectar. Repetir toda vez que abrir o Revit.'
    Write-Host '4. Conferir a ligação:'
    Write-Host "   & `"$server`" --check"
    Write-Host ''
    Write-Host 'Todos os comandos estão ligados, inclusive send_code_to_revit, que deixa a IA executar código neste PC.'
    Write-Host 'Para desligar algum: painel AZAMCP > Configurações.'
}
catch {
    Write-Host "Erro: $($_.Exception.Message)"
    try {
        $changed | ForEach-Object { Restore-Plugin $_ $backups }
        Write-Host 'A instalação não foi concluída, e o plugin do Revit ficou como estava antes.'
    }
    catch {
        $keepTemp = $true
        Write-Host "Também não deu para voltar o plugin ao que era ($($_.Exception.Message)). A cópia do que havia está em $backups"
    }
    exit 1
}
finally {
    if (-not $keepTemp) { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
}

exit 0
