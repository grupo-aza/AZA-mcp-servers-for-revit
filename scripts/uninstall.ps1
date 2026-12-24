<#
.SYNOPSIS
    Remove o AZAMCP do usuário atual do Windows.
.DESCRIPTION
    Remove o plugin de todos os Revit, o servidor MCP e a entrada na lista de aplicativos do Windows. Guarda os dados
    que a IA salvou (%LOCALAPPDATA%\AZAMCP\revit-data.db), salvo com -RemoveData. Não altera a configuração de
    nenhum programa de IA: no fim, mostra como tirar o registro.
    Saída: 0 removido, 1 erro, 2 o Revit está aberto.
.PARAMETER RemoveData
    Apaga também os dados salvos. Não dá para recuperar.
.PARAMETER Pause
    Espera Enter antes de fechar a janela. A lista de aplicativos do Windows usa isso.
#>
param(
    [switch]$RemoveData,
    [switch]$Pause
)

# Runs on Windows PowerShell 5.1, which every Windows has. Keep the BOM: without it, 5.1 garbles the accents.
$ErrorActionPreference = 'Stop'
[Environment]::CurrentDirectory = [IO.Path]::GetTempPath() # Windows can't delete the folder a process is in.
try { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { Write-Verbose 'No console.' }

$programDir = Join-Path $env:LOCALAPPDATA 'Programs\AZAMCP'
$server = Join-Path $programDir 'azamcp-server.exe'
$dataDir = Join-Path $env:LOCALAPPDATA 'AZAMCP'
$addinsRoot = Join-Path $env:APPDATA 'Autodesk\Revit\Addins'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AZAMCP'

function Stop-Uninstall($code) {
    if ($Pause) { Read-Host 'Pressione Enter para fechar' | Out-Null }
    exit $code
}

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Host 'O Revit está aberto. Salve o trabalho, feche o Revit e rode a remoção de novo.'
    Stop-Uninstall 2
}

try {
    $removed = @()

    # The manifest marks an AZAMCP install: the upstream project uses the same plugin folder name with its own manifest.
    $manifests = @(Get-ChildItem $addinsRoot -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'AZAMCP.addin' } | Where-Object { Test-Path $_ })
    foreach ($manifest in $manifests) {
        $addins = Split-Path $manifest
        $plugin = Join-Path $addins 'revit_mcp_plugin'
        if (Test-Path $plugin) { Remove-Item $plugin -Recurse -Force }

        # Last, so that a failure above leaves the mark and running this again finishes the job.
        Remove-Item $manifest -Force
        $removed += "plugin do Revit $(Split-Path $addins -Leaf)"
    }

    if (Test-Path $programDir) {
        # Windows can't delete the server while an AI client is running it.
        # Matched by the end of the path, because Windows may report the user's folder by its short name.
        $session = (Get-Process -Id $PID).SessionId
        $running = @(Get-Process azamcp-server* -ErrorAction SilentlyContinue |
            Where-Object { $_.SessionId -eq $session -and $_.Path -like '*\Programs\AZAMCP\azamcp-server*' })
        if ($running.Count -gt 0) {
            $running | Stop-Process -Force
            $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
        }

        Remove-Item $programDir -Recurse -Force
        $removed += 'servidor MCP'
    }

    # Written by the plugin on each connection; useless without it. Versions before 2.0.0-beta.2 wrote connection.json.
    foreach ($name in 'connections', 'connection.json') {
        $connection = Join-Path $dataDir $name
        if (Test-Path $connection) { Remove-Item $connection -Recurse -Force }
    }

    $kept = $false
    if (Test-Path $dataDir) {
        if ($RemoveData -or -not (Get-ChildItem $dataDir -Force)) { Remove-Item $dataDir -Recurse -Force }
        else { $kept = $true }
    }

    if (Test-Path $uninstallKey) { Remove-Item $uninstallKey -Recurse -Force }

    if ($removed.Count -eq 0) { Write-Host 'O AZAMCP não estava instalado para este usuário.' }
    else { Write-Host "AZAMCP removido: $($removed -join ', ')." }

    if ($kept) { Write-Host "Os dados que a IA salvou continuam em $dataDir. Para apagar também, exclua essa pasta." }
    Write-Host ''
    Write-Host 'Falta tirar o registro do programa de IA. No Claude Code:'
    Write-Host '   claude mcp remove --scope user azamcp'
    Write-Host "Nos outros, apague a entrada que aponta para $server"
}
catch {
    Write-Host "Erro: $($_.Exception.Message)"
    Write-Host 'Parte do AZAMCP pode ter ficado. Feche os programas de IA e rode a remoção de novo.'
    Stop-Uninstall 1
}

Stop-Uninstall 0
