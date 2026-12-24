<#
.SYNOPSIS
    Installs, updates and removes AZAMCP in a throwaway profile, without Revit.
.PARAMETER Files
    Folder with a built release to test. Without it, small stand-ins are used.
.PARAMETER Server
    The azamcp-server.exe to use with the stand-ins. Needed on Windows.
#>
param([string]$Files, [string]$Server)

$ErrorActionPreference = 'Stop'
$scripts = Split-Path $PSScriptRoot
$onWindows = $env:OS -eq 'Windows_NT'
$root = Join-Path ([IO.Path]::GetTempPath()) "azamcp-install-test-$([guid]::NewGuid().ToString('N'))"
$shell = (Get-Process -Id $PID).Path
$allCommands = @(([IO.File]::ReadAllText((Join-Path (Split-Path $scripts) 'command.json')) | ConvertFrom-Json).commands | ForEach-Object { $_.commandName })
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AZAMCP'

if ($onWindows -and (Test-Path $uninstallKey)) { throw 'AZAMCP is installed for this user. The test would remove its entry from the list of apps.' }

function Assert($condition, $what) {
    if (-not $condition) { throw "FAILED: $what" }
    Write-Host "  ok: $what"
}

function Invoke-Script($name, $expectedCode) {
    # Windows gives every new process the real ProgramFiles, so the throwaway one is set from inside.
    $quoted = $args | ForEach-Object { if ("$_" -like '-*') { $_ } else { "'$_'" } }
    $command = "`$env:ProgramFiles = '$programFiles'; & '$(Join-Path $scripts $name)' $quoted; exit `$LASTEXITCODE"
    $output = & $shell -NoProfile -ExecutionPolicy Bypass -Command $command | Out-String
    $code = $LASTEXITCODE
    if ($code -ne $expectedCode) { throw "FAILED: $name $args returned $code instead of $expectedCode`n$output" }
    Write-Host "  ok: $name $args returned $code"
    $output
}

function New-File($path, $text) {
    New-Item (Split-Path $path) -ItemType Directory -Force | Out-Null
    [IO.File]::WriteAllText($path, $text)
}

function New-Release($folder, $years, $skipDll) {
    New-Item $folder -ItemType Directory | Out-Null
    foreach ($year in $years) {
        $package = Join-Path $root "package-$([guid]::NewGuid().ToString('N'))"
        New-File (Join-Path $package 'AZAMCP.addin') '<RevitAddIns/>'
        New-File (Join-Path $package 'revit_mcp_plugin\RevitMCPPlugin.dll') 'plugin'
        $set = Join-Path $package 'revit_mcp_plugin\Commands\RevitMCPCommandSet'
        New-Item (Join-Path $set "$year") -ItemType Directory -Force | Out-Null
        if (-not $skipDll) { New-File (Join-Path $set "$year\RevitMCPCommandSet.dll") 'commands' }
        Copy-Item (Join-Path (Split-Path $scripts) 'command.json') $set
        Compress-Archive (Join-Path $package '*') (Join-Path $folder "AZAMCP-v0.0.0-Revit$year.zip")
    }

    Copy-Item (Join-Path $scripts 'uninstall.ps1') $folder
    $exe = Join-Path $folder 'azamcp-server.exe'
    if ($Server) { Copy-Item $Server $exe }
    else {
        [IO.File]::WriteAllText($exe, "#!/bin/sh`necho 0.0.0`n")
        & chmod +x $exe
    }
}

function Get-Enabled($year) {
    $file = Join-Path $addins "$year\revit_mcp_plugin\Commands\commandRegistry.json"
    @(([IO.File]::ReadAllText($file) | ConvertFrom-Json).commands | ForEach-Object { $_.commandName })
}

$saved = @{}
'APPDATA', 'LOCALAPPDATA', 'OS' | ForEach-Object { $saved[$_] = [Environment]::GetEnvironmentVariable($_) }
$running = $null
try {
    $env:APPDATA = Join-Path $root 'Roaming'
    $env:LOCALAPPDATA = Join-Path $root 'Local'
    $programFiles = Join-Path $root 'Program Files'
    $env:OS = 'Windows_NT'
    New-Item $env:APPDATA, $env:LOCALAPPDATA, $programFiles -ItemType Directory -Force | Out-Null
    $addins = Join-Path $env:APPDATA 'Autodesk\Revit\Addins'
    $programDir = Join-Path $env:LOCALAPPDATA 'Programs\AZAMCP'
    $installedServer = Join-Path $programDir 'azamcp-server.exe'

    if (-not $Files) {
        $Files = Join-Path $root 'release'
        New-Release $Files @(2024, 2025)
    }

    Write-Host 'Without Revit'
    $output = Invoke-Script 'install.ps1' 1 -Source $Files
    Assert ($output -match 'Nenhum Revit') 'says that no Revit was found'

    Write-Host 'First install, over the upstream project'
    New-File (Join-Path $programFiles 'Autodesk\Revit 2024\Revit.exe') ''
    New-File (Join-Path $programFiles 'Autodesk\Revit 2025\Revit.exe') ''
    New-File (Join-Path $addins '2025\mcp-servers-for-revit.addin') 'upstream'
    New-File (Join-Path $addins '2025\Outro.addin') 'someone else'
    New-File (Join-Path $addins '2023\mcp-servers-for-revit.addin') 'upstream'
    New-File (Join-Path $addins '2023\revit_mcp_plugin\RevitMCPPlugin.dll') 'upstream'
    $output = Invoke-Script 'install.ps1' 0 -Source $Files
    Assert ($output.Contains($installedServer)) 'prints the path of the server'
    foreach ($year in 2024, 2025) {
        Assert (Test-Path (Join-Path $addins "$year\AZAMCP.addin")) "puts the plugin in Revit $year"
        Assert (-not (Compare-Object $allCommands (Get-Enabled $year))) "enables every command in Revit $year"
    }

    $entry = ([IO.File]::ReadAllText((Join-Path $addins '2025\revit_mcp_plugin\Commands\commandRegistry.json')) | ConvertFrom-Json).commands[0]
    Assert ($entry.assemblyPath -eq 'RevitMCPCommandSet\{VERSION}\RevitMCPCommandSet.dll') 'points commands at the assembly of each Revit'
    Assert (-not (Test-Path (Join-Path $addins '2025\mcp-servers-for-revit.addin'))) 'replaces the upstream manifest'
    Assert (Test-Path (Join-Path $addins '2025\Outro.addin')) 'leaves other add-ins alone'
    Assert (& $installedServer --version) 'leaves a server that runs'
    if ($onWindows) {
        Assert ((Get-ItemProperty $uninstallKey).DisplayName -eq 'AZAMCP para Revit') "adds AZAMCP to Windows' list of apps"
    }

    Write-Host 'Update, with the server in use'
    $registry = Join-Path $addins '2025\revit_mcp_plugin\Commands\commandRegistry.json'
    $json = [IO.File]::ReadAllText($registry) | ConvertFrom-Json
    $json.commands = @($json.commands | Where-Object { $_.commandName -ne 'send_code_to_revit' }) +
        [pscustomobject]@{ commandName = 'other_command'; assemblyPath = 'Other\{VERSION}\Other.dll'; enabled = $true }
    [IO.File]::WriteAllText($registry, ($json | ConvertTo-Json -Depth 6))
    New-File (Join-Path $addins '2025\revit_mcp_plugin\Commands\Other\command.json') '{}'

    # As an older version that didn't have say_hello yet.
    $oldManifest = Join-Path $addins '2025\revit_mcp_plugin\Commands\RevitMCPCommandSet\command.json'
    $json = [IO.File]::ReadAllText($oldManifest) | ConvertFrom-Json
    $json.commands = @($json.commands | Where-Object { $_.commandName -ne 'say_hello' })
    [IO.File]::WriteAllText($oldManifest, ($json | ConvertTo-Json -Depth 6))
    if ($onWindows) {
        $start = New-Object Diagnostics.ProcessStartInfo $installedServer
        $start.UseShellExecute = $false
        $start.RedirectStandardInput = $true
        $running = [Diagnostics.Process]::Start($start)
        Start-Sleep 2
        Assert (-not $running.HasExited) 'the old server is running'
    }

    Invoke-Script 'install.ps1' 0 -Source $Files | Out-Null
    $expected = @($allCommands | Where-Object { $_ -ne 'send_code_to_revit' }) + 'other_command'
    Assert (-not (Compare-Object $expected (Get-Enabled 2025))) 'keeps what the user turned off, and enables new commands'
    Assert (Test-Path (Join-Path $addins '2025\revit_mcp_plugin\Commands\Other\command.json')) 'keeps command sets from others'
    Assert ((Get-Enabled 2024) -contains 'send_code_to_revit') 'treats each Revit on its own'
    Assert (& $installedServer --version) 'leaves a server that runs'

    Write-Host 'Failed installs'
    $marker = Join-Path $addins '2024\revit_mcp_plugin\marker.txt'
    New-File $marker ''
    if (-not $onWindows -or $Server) {
        $broken = Join-Path $root 'broken'
        New-Release $broken @(2024) $true
        $output = Invoke-Script 'install.ps1' 1 -Source $broken -RevitYear 2024
        Assert ($output -match 'incompleto') 'refuses an incomplete package'
        Assert (Test-Path $marker) 'without touching what is installed'

        # A file where the folder of Revit 2026 should be makes the copy fail after 2024 is done.
        $halfway = Join-Path $root 'halfway'
        New-Release $halfway @(2024, 2026)
        New-File (Join-Path $addins '2026') ''
        Invoke-Script 'install.ps1' 1 -Source $halfway -RevitYear '2024,2026' | Out-Null
        Assert (Test-Path $marker) 'puts back the Revit it had already updated'
        Remove-Item (Join-Path $addins '2026')
    }

    Invoke-Script 'install.ps1' 1 -Source $Files -RevitYear 2019 | Out-Null

    Write-Host 'Uninstall'
    $data = Join-Path $env:LOCALAPPDATA 'AZAMCP'
    New-File (Join-Path $data 'revit-data.db') 'data'
    New-File (Join-Path $data 'connection.json') '{}'
    New-File (Join-Path $data 'connections\1234.json') '{}'
    $output = Invoke-Script 'uninstall.ps1' 0
    Assert ($output -match '2024.*2025.*servidor') 'says what it removed'
    foreach ($year in 2024, 2025) {
        Assert (-not (Test-Path (Join-Path $addins "$year\AZAMCP.addin"))) "removes the manifest from Revit $year"
        Assert (-not (Test-Path (Join-Path $addins "$year\revit_mcp_plugin"))) "removes the plugin from Revit $year"
    }

    Assert (-not (Test-Path $programDir)) 'removes the server, even if it was running'
    Assert (Test-Path (Join-Path $addins '2025\Outro.addin')) 'leaves other add-ins alone'
    Assert (Test-Path (Join-Path $addins '2023\revit_mcp_plugin\RevitMCPPlugin.dll')) 'leaves an upstream install alone'
    Assert ((Get-ChildItem $data).Name -eq 'revit-data.db') 'keeps only the saved data'
    if ($onWindows) { Assert (-not (Test-Path $uninstallKey)) "leaves Windows' list of apps" }

    $output = Invoke-Script 'uninstall.ps1' 0 -RemoveData
    Assert ($output -match 'instalado para este') 'can run again'
    Assert (-not (Test-Path $data)) 'removes the saved data when asked'

    $left = @(Get-ChildItem ([IO.Path]::GetTempPath()) -Filter 'AZAMCP-*' -Directory | Where-Object { $_.Name -cmatch '^AZAMCP-[0-9a-f]{32}$' })
    Assert ($left.Count -eq 0) 'leaves nothing in the temp folder'
    Write-Host 'All installer tests passed.'
}
finally {
    if ($running -and -not $running.HasExited) { $running.Kill() }
    $saved.GetEnumerator() | ForEach-Object { [Environment]::SetEnvironmentVariable($_.Key, $_.Value) }
    if ($onWindows) { Remove-Item $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue }
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}
