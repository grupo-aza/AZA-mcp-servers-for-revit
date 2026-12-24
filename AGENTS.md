# AZAMCP: guia para agentes de IA

O AZAMCP liga uma IA ao Revit aberto no Windows. Tem um plugin, que roda dentro do Revit, e um servidor MCP, `azamcp-server.exe`, que o programa de IA inicia.

Se pediram para instalar, atualizar ou remover, siga as seções abaixo. Se pediram para mexer no código, vá para [Desenvolvimento](#desenvolvimento).

## Instalar ou atualizar

Rode no PC Windows onde está o Revit, com o usuário que usa o Revit. Não precisa de administrador, Node.js nem Bun.

1. O Revit precisa estar fechado. Se estiver aberto, peça à pessoa para salvar e fechar. **Nunca encerre o Revit à força**: ela perderia o trabalho.

2. No PowerShell:

   ```powershell
   $script = "$env:TEMP\azamcp-install.ps1"
   Invoke-WebRequest https://raw.githubusercontent.com/grupo-aza/AZA-mcp-servers-for-revit/main/scripts/install.ps1 -OutFile $script -UseBasicParsing
   powershell -NoProfile -ExecutionPolicy Bypass -File $script
   ```

   O script acha as versões do Revit de 2020 a 2026, baixa a versão mais nova do AZAMCP, confere os arquivos e instala. Se houver uma instalação anterior, atualiza e mantém desligados os comandos que a pessoa desligou.

   | Código de saída | Significado |
   | --- | --- |
   | 0 | Instalado. O caminho do servidor aparece na saída |
   | 1 | Erro, explicado na saída. O plugin do Revit ficou como estava |
   | 2 | O Revit está aberto |

   Opções: `-RevitYear 2025` escolhe os anos (`2024,2025` para mais de um), `-Version v2.0.0` escolhe a versão, `-Source <pasta>` instala de arquivos já baixados.

3. Registre o servidor no programa de IA. O instalador não faz isso. O caminho é `%LOCALAPPDATA%\Programs\AZAMCP\azamcp-server.exe`, sem argumentos, por stdio.

   **Claude Code**, no PowerShell:

   ```powershell
   claude mcp add --scope user azamcp -- "$env:LOCALAPPDATA\Programs\AZAMCP\azamcp-server.exe"
   ```

   **Codex**, no PowerShell:

   ```powershell
   codex mcp add azamcp -- "$env:LOCALAPPDATA\Programs\AZAMCP\azamcp-server.exe"
   ```

   **Claude Desktop e outros que usam `mcpServers` em JSON**: acrescente a entrada abaixo sem apagar as que já existem, com o caminho completo, porque variáveis como `%LOCALAPPDATA%` não são trocadas ali. No Claude Desktop, o arquivo certo é o que abre em Configurações > Desenvolvedor > Editar configuração.

   ```json
   {
     "mcpServers": {
       "azamcp": {
         "command": "C:\\Users\\NOME\\AppData\\Local\\Programs\\AZAMCP\\azamcp-server.exe"
       }
     }
   }
   ```

   Se houver uma entrada antiga `mcp-server-for-revit`, tire com a concordância da pessoa: as ferramentas apareceriam em dobro.

4. Peça à pessoa, porque só ela pode fazer:
   - abrir o Revit e um projeto. Se o Revit perguntar sobre o suplemento AZAMCP, escolher **Sempre carregar**;
   - na aba **Complementos**, painel **AZAMCP**, clicar em **Conectar** e depois em **OK** no aviso de servidor iniciado. Até o OK, o Revit não atende a IA. Isso se repete toda vez que o Revit abre.

5. Confira a ligação, mesmo antes de reiniciar o programa de IA:

   ```powershell
   & "$env:LOCALAPPDATA\Programs\AZAMCP\azamcp-server.exe" --check
   ```

   Sai com 0 se o Revit respondeu. Se não, a saída diz o que falta.

6. Se as ferramentas do AZAMCP não aparecerem para você, peça à pessoa para fechar e abrir o programa de IA.

7. Conte à pessoa que todos os comandos vêm ligados, inclusive `send_code_to_revit`, que deixa a IA executar código no PC dela. Para desligar algum: painel **AZAMCP** > **Configurações**.

## Remover

1. O Revit precisa estar fechado, como na instalação.

2. No PowerShell:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\AZAMCP\uninstall.ps1"
   ```

   Remove o plugin de todos os Revit, o servidor e a entrada na lista de aplicativos do Windows. Os códigos de saída são os mesmos da instalação.

   Os dados que a IA salvou com `store_project_data` e `store_room_data` ficam em `%LOCALAPPDATA%\AZAMCP`. Só use `-RemoveData`, que apaga esses dados sem volta, se a pessoa pedir.

3. Tire o registro do programa de IA: `claude mcp remove --scope user azamcp`, `codex mcp remove azamcp`, ou apague a entrada `azamcp` do JSON.

A pessoa também pode remover sem IA: Configurações do Windows > Aplicativos > **AZAMCP para Revit** > Desinstalar.

## Usar

- Comece por `get_current_view_info`, para saber que projeto está aberto.
- Com mais de um Revit conectado, os comandos pedem que você escolha um: `choose_revit` mostra o projeto aberto em cada janela. Na dúvida, pergunte à pessoa.
- Antes de uma alteração grande, use `dryRun`: o Revit faz a alteração, conta o que mudaria e volta atrás. `undo_last_change` desfaz a última.
- Depois de criar algo, olhe o resultado com `get_view_image`, passando os ids criados em `elementIds`.
- Para criar uma família, comece por `list_family_templates` e, se o modelo for de porta, janela ou outro que já traz medidas, por `get_family_definition`. Em `create_family`, use `onlyPreview` até a peça ficar certa. `edit_family` muda uma cópia; só use `replaceOriginal` se a pessoa pedir para mudar as peças que já estão no projeto.
- Antes de levar um tubo ou eletroduto a um aparelho, use `get_connectors` para saber onde ele se liga.
- Se um comando demorar ou der erro no Revit, não tome conta da tela da pessoa: `get_revit_status` mostra a janela que está travando o Revit, com texto, botões e imagem, e `answer_revit_dialog` clica em um botão. Escolha o que preserva o trabalho da pessoa e conte o que clicou.
- Erros e avisos que um comando provoca voltam na resposta, em `revitMessages`.

## Desenvolvimento

O [README](README.md#development) explica como compilar e testar, e a seção [Releasing](README.md#releasing), como publicar uma versão.

- `server/`: servidor MCP, em TypeScript com Bun. Ferramenta nova entra também em `server/src/tools/register.ts`.
- `plugin/`: suplemento do Revit, em C#. `commandset/`: os comandos, em C#. Comando novo entra também em `command.json`.
- `scripts/install.ps1` e `scripts/uninstall.ps1` rodam no Windows PowerShell 5.1. Mantenha neles o BOM de UTF-8, ou os acentos quebram.
- Testes que não precisam do Revit: `bun test` em `server/`, `dotnet test tests/unit` e `scripts/tests/install.tests.ps1`.
