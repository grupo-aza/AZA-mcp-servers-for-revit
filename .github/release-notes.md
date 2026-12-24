## Instalar

Com uma IA que roda comandos no PC do Revit, como o Claude Code ou o Codex, envie:

> Instale o AZAMCP {TAG} neste PC seguindo https://github.com/grupo-aza/AZA-mcp-servers-for-revit/releases/tag/{TAG}

Sem IA, feche o Revit e rode no PowerShell:

```powershell
$script = "$env:TEMP\azamcp-install.ps1"
Invoke-WebRequest https://github.com/grupo-aza/AZA-mcp-servers-for-revit/releases/download/{TAG}/install.ps1 -OutFile $script -UseBasicParsing
powershell -NoProfile -ExecutionPolicy Bypass -File $script -Version {TAG}
```

O instalador mostra o que falta fazer depois. O passo a passo completo, inclusive para a IA, está no [guia desta versão](https://github.com/grupo-aza/AZA-mcp-servers-for-revit/blob/{TAG}/AGENTS.md). Nele, use o comando acima no lugar do passo 2.

## Remover

Feche o Revit e vá em Configurações do Windows > Aplicativos > **AZAMCP para Revit** > Desinstalar. Depois, tire o AZAMCP do programa de IA.
