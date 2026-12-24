[![Cover Image](./assets/cover.png?v=2)](https://github.com/mcp-servers-for-revit/mcp-servers-for-revit)

# AZAMCP

**Connect AI assistants to Autodesk Revit via the Model Context Protocol.**

AZAMCP is AZA's fork of [mcp-servers-for-revit](https://github.com/mcp-servers-for-revit/mcp-servers-for-revit). It lets AI clients such as Claude read, create, modify, and delete elements in Revit projects. It has three parts: an MCP server that exposes tools to the AI, a C# add-in that runs inside Revit, and a command set with the actual Revit API operations.

## Architecture

```mermaid
flowchart LR
    Client["MCP Client<br/>(Claude, Cline, etc.)"]
    Server["MCP Server<br/><code>server/</code>"]
    Plugin["Revit Plugin<br/><code>plugin/</code>"]
    CommandSet["Command Set<br/><code>commandset/</code>"]
    Revit["Revit API"]

    Client <-->|stdio| Server
    Server <-->|named pipe, this PC and user only| Plugin
    Plugin -->|loads| CommandSet
    CommandSet -->|executes| Revit
```

The **MCP Server** (TypeScript) translates tool calls from AI clients into JSON-RPC messages sent over a named pipe that only the same Windows user can open. The **Revit Plugin** (C#) runs inside Revit, listens for those messages, and dispatches them to the **Command Set** (C#), which executes the actual Revit API operations and returns results back up the chain.

## Installation

You need Windows and Revit 2020 to 2026. Administrator rights, Node.js and Bun aren't needed.

### With an AI assistant

Send this to an assistant that can run commands on the PC with Revit, such as Claude Code or Codex:

> Instale o AZAMCP neste PC seguindo https://github.com/grupo-aza/AZA-mcp-servers-for-revit/blob/main/AGENTS.md

It closes with two things only you can do: choose **Always Load** (Sempre carregar) if Revit asks about the AZAMCP add-in, and click **Conectar** in the **Add-Ins** (Complementos) tab.

### By hand

1. Close Revit and run this in PowerShell:

   ```powershell
   $script = "$env:TEMP\azamcp-install.ps1"
   Invoke-WebRequest https://raw.githubusercontent.com/grupo-aza/AZA-mcp-servers-for-revit/main/scripts/install.ps1 -OutFile $script -UseBasicParsing
   powershell -NoProfile -ExecutionPolicy Bypass -File $script
   ```

   It installs the newest [release](https://github.com/grupo-aza/AZA-mcp-servers-for-revit/releases) in every supported Revit it finds. Run it again to update.

2. Register `%LOCALAPPDATA%\Programs\AZAMCP\azamcp-server.exe` in your AI client. [AGENTS.md](AGENTS.md#instalar-ou-atualizar) has the command or setting for each one (in Portuguese).

3. Open Revit and choose **Always Load** if it asks about AZAMCP. In the **Add-Ins** (Complementos) tab, **AZAMCP** panel, click **Conectar**, then **OK** in the message that the server started. Do so each time you open Revit.

4. Check the connection:

   ```powershell
   & "$env:LOCALAPPDATA\Programs\AZAMCP\azamcp-server.exe" --check
   ```

> [!IMPORTANT]
> The installer enables every command, including `send_code_to_revit`, which lets the AI run code on your PC. Turn off the ones you don't want in **AZAMCP** > **Configurações**. Updates keep them off.

The upstream `mcp-server-for-revit` package on npm can't be used as the server: this plugin rejects it because it doesn't send the session token.

### Uninstalling

Close Revit, then go to Windows Settings > Apps > **AZAMCP para Revit** > Uninstall, ask your AI assistant, or run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\AZAMCP\uninstall.ps1"
```

This removes the plugin from every Revit and the server. Afterwards, remove the entry from your AI client, e.g. `claude mcp remove --scope user azamcp`.

Data saved with `store_project_data` and `store_room_data` stays in `%LOCALAPPDATA%\AZAMCP\revit-data.db` unless you add `-RemoveData`.

## Connection Security

The plugin can run arbitrary C# through `send_code_to_revit`, so it only accepts local, authenticated connections:

- It listens on a Windows named pipe that only your Windows user can open. Other users, other machines and web pages can't reach it, and it uses no network port.
- Each time you click **Conectar**, it opens a pipe with a new random name and writes that name and a new random token to `%LOCALAPPDATA%\AZAMCP\connections`. The MCP server reads them there and sends the token with every request. Requests without it are rejected.
- Each open Revit has its own pipe. When more than one is connected, the AI has to pick one with `choose_revit` first, so it can't change the wrong model by accident.

The MCP server therefore has to run on the same machine, as the same Windows user, as Revit. Update the plugin and the MCP server together: they don't find each other if only one is from 2.0.0-beta.1.

## Supported Tools

| Tool | Description |
| ---- | ----------- |
| `get_current_view_info` | Get current active view info |
| `get_connectors` | Connection points of fixtures, equipment, pipes and conduits: position, direction, size, system |
| `get_view_image` | Picture of a view, a sheet, or a temporary 3D cut around elements |
| `get_current_view_elements` | Get elements from the current active view |
| `get_available_family_types` | Get available family types in current project |
| `get_selected_elements` | Get currently selected elements |
| `get_material_quantities` | Calculate material quantities and takeoffs |
| `ai_element_filter` | Intelligent element querying tool for AI assistants |
| `analyze_model_statistics` | Analyze model complexity with element counts |
| `create_point_based_element` | Create point-based elements (door, window, furniture) |
| `create_line_based_element` | Create line-based elements (wall, beam) |
| `create_surface_based_element` | Create surface-based elements (floor, ceiling, roof) |
| `create_pipes_and_conduits` | Create pipes or conduits and the fittings where they meet |
| `connect_pipes_and_conduits` | Join existing pipes or conduits to each other and to fixtures or equipment |
| `create_grid` | Create a grid system with smart spacing generation |
| `create_level` | Create levels at specified elevations |
| `create_room` | Create and place rooms at specified locations |
| `create_openings` | Cut openings in walls, floors, roofs and ceilings, and shafts through several floors |
| `create_stairs` | Create straight, L and U stairs between two levels, with risers and treads that fit the rule |
| `create_railings` | Create railings along a path or on a stair or ramp |
| `check_stairs` | Check risers, treads, widths and landings of the stairs against NBR 9050 |
| `create_room_separators` | Divide a space into rooms where there is no wall |
| `create_room_floors` | Create a finish floor in each room, with a type chosen by the room's name |
| `create_area_plans` | Create area plans with their boundaries, areas and tags |
| `create_dimensions` | Create dimension annotations in the current view |
| `dimension_grids` | Add overall and bay-by-bay grid dimensions to the active plan view at chosen sides |
| `dimension_rooms` | Dimension the clear width and length inside rooms |
| `create_structural_framing_system` | Create a structural beam framing system |
| `delete_element` | Delete elements by ID |
| `operate_element` | Operate on elements (select, setColor, hide, etc.) |
| `set_element_parameters` | Write parameter values on elements or types and read them back |
| `color_elements` | Color elements based on a parameter value |
| `tag_all_walls` | Tag all walls in the current view |
| `tag_all_rooms` | Tag all rooms in the current view |
| `list_views` | List views, sheets, view templates, view types, title blocks and levels |
| `create_views` | Create plans, sections, elevations, callouts, 3D and drafting views, or duplicate a view |
| `create_legend` | Create a legend that draws and names types, from an existing one |
| `set_view_properties` | Change a view's name, scale, detail level, template, crop and visible categories |
| `set_view_filters` | Create view filters and give what they catch a color, transparency or halftone, or hide it |
| `set_view_templates` | Create view templates, choose the settings they control, and apply them |
| `create_sheets` | Create sheets with a title block |
| `set_sheet_collections` | Create and rename sheet collections and move sheets between them (Revit 2025+) |
| `place_views_on_sheet` | Put views and schedules on a sheet, or move them |
| `align_views_on_sheets` | Put views at the same place on their sheets as a reference view |
| `transform_elements` | Move, copy, rotate, mirror, pin or unpin elements |
| `change_element_type` | Swap elements to another type |
| `get_type_layers` | Read the layers of wall, floor, roof and ceiling types |
| `set_type_layers` | Set the layers of a wall, floor, roof or ceiling type, on a copy unless asked |
| `join_elements` | Join or unjoin geometry, or set which element cuts the other |
| `list_annotation_types` | List text types, line styles, filled regions, tags and dimension types |
| `tag_elements` | Tag elements of any category in a view |
| `find_overlapping_annotations` | Find tags, texts, dimension values and views on sheets that cover each other |
| `create_text_notes` | Write text notes in a view or sheet |
| `create_detail_lines` | Draw detail lines in a view |
| `create_filled_regions` | Draw filled regions in a view |
| `export_pdf` | Export sheets and views to PDF, together or one file each (Revit 2022+) |
| `export_dwg` | Export sheets and views to DWG with the project's export setup |
| `export_ifc` | Export the model, or what a view shows, to IFC |
| `export_schedules` | Export schedules to CSV files for Excel |
| `save_model` | Save the open model |
| `save_model_copy` | Copy the model's file while the user stays in the original |
| `load_families` | Load family files into the project |
| `link_files` | Link Revit, IFC and DWG files |
| `check_pipe_network` | Find pipes with too little slope, low points and open ends |
| `set_pipe_slope` | Slope a run of connected pipes, keeping its outlet in place |
| `insert_on_pipes` | Insert valves and other accessories in the middle of pipes |
| `number_stacks` | Name vertical pipe stacks across all floors |
| `list_family_templates` | List the family templates installed with Revit |
| `get_family_definition` | See the parameters, types, planes, forms and connectors of a family, template or .rfa file |
| `create_family` | Create a parametric family, 3D or 2D, with types and pipe connectors; saves the .rfa and loads it |
| `edit_family` | Change a copy of a family, or the family itself when asked |
| `export_room_data` | Export all room data from the project |
| `list_schedules` | List the model's schedules and their columns |
| `get_schedule_data` | Read a schedule's rows as Revit displays them |
| `create_schedule` | Create a schedule, material takeoff, sheet list or view list |
| `edit_schedule` | Change a schedule's columns, filters, sorting, grouping and totals |
| `get_api_help` | Look up types and members in the running Revit version's API |
| `get_revit_status` | Read the dialog that is blocking Revit, with a picture, or say which command is still running |
| `choose_revit` | List the open Revits and pick the one to work on |
| `answer_revit_dialog` | Press a button of the dialog that is blocking Revit |
| `undo_last_change` | Undo AZAMCP's last change, if nothing else changed the model since |
| `store_project_data` | Store project metadata in local database |
| `store_room_data` | Store room metadata in local database |
| `query_stored_data` | Query stored project and room data |
| `send_code_to_revit` | Send C# code to Revit to execute |
| `say_hello` | Display a greeting dialog in Revit (connection test) |

### Rehearsing and undoing changes

Every tool that changes the model takes `dryRun`. Revit then makes the change, reports what it would add, modify and delete, and rolls it back. `operate_element` can't rehearse `Select` and `SelectionBox`, which only affect what is shown on screen. In `send_code_to_revit`, only changes to the model are rolled back, not files the code writes.

While a command runs, Revit doesn't stop on error windows. Warnings are accepted, errors undo the command, and any other dialog is declined; the reply to the AI says what each one said.

Each change is one step in Revit's undo list, named `AZAMCP: <command>`. `undo_last_change` takes back the last one, and refuses if anything else has changed the model since.

## Testing

### Without Revit

`tests/unit` covers the logic that doesn't depend on Revit. It runs on any computer with the .NET 8 SDK:

```bash
dotnet test tests/unit
```

`scripts/tests/install.tests.ps1` installs, updates and removes AZAMCP in a throwaway profile. On Windows, build the server first:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/tests/install.tests.ps1 -Server server/dist/azamcp-server.exe
```

### Inside Revit

The test project uses [Nice3point.TUnit.Revit](https://github.com/Nice3point/RevitUnit) to run integration tests against a live Revit instance. No separate addin installation is required — the framework injects into the running Revit process automatically.

### Prerequisites

- **.NET 10 SDK** — required by Nice3point.Revit.Sdk 6.1.0. Install via `winget install Microsoft.DotNet.SDK.10`
- **Autodesk Revit 2026** (or 2025) — must be installed and licensed on your machine

### Running Tests

1. Open Revit 2026 (or 2025) and wait for it to fully load
2. Run the tests from the command line:

```bash
# For Revit 2026
dotnet test -c Debug.R26 -r win-x64 tests/commandset

# For Revit 2025
dotnet test -c Debug.R25 -r win-x64 tests/commandset
```

> **Note:** The `-r win-x64` flag is required on ARM64 machines because the Revit API assemblies are x64-only.

> **Note:** The tests run on the newest .NET installed, because they load Revit's own assemblies and a Revit update can move them to a newer .NET: Revit 2025.5 runs on .NET 10. If every test fails with `Could not load file or assembly 'System.Runtime, Version=...'`, install the .NET SDK of that version.

Alternatively, you can use `dotnet run`:

```bash
cd tests/commandset
dotnet run -c Debug.R26
```

### IDE Support

- **JetBrains Rider** — enable "Testing Platform support" in Settings > Build, Execution, Deployment > Unit Testing > Testing Platform
- **Visual Studio** — tests should be discoverable through the standard Test Explorer

### Test Structure

| Directory | Purpose |
|-----------|---------|
| `tests/commandset/CommandRunner.cs` | Runs a command on a model, from the JSON the server sends to the JSON it gets back |
| `tests/commandset/TestModels.cs`, `House.cs`, `Mep/PipeRun.cs` | Models and things in them for the tests to work on |
| `tests/commandset/Annotation/` | Room dimensions and overlapping annotations |
| `tests/commandset/Architecture/` | Levels, rooms, openings, type layers, floors, area plans, stairs and railings |
| `tests/commandset/DataExtraction/` | Model statistics, room data export and material quantities |
| `tests/commandset/Families/` | Creating and editing families |
| `tests/commandset/Mep/` | Pipe slopes, network checks and stack numbering |
| `tests/commandset/Schedules/` | Creating and editing schedules |
| `tests/commandset/Views/` | Views, sheets, legends, filters and view templates |
| `tests/revit-ui-stub/` | Stands in for `RevitAPIUI.dll`, which only loads with Revit's window |

### Writing New Tests

Run the command itself, on a model of its own, and check the model or the answer:

```csharp
public class MyCommandTests : RevitApiTest
{
    private static Document _doc;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup() => _doc = TestModels.Architecture(Application);

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task ListViews_ReturnsTheModelsViews()
    {
        JObject result = CommandRunner.Run<ListViewsCommand>(_doc, new { });

        await Assert.That(result["views"]!.Count()).IsGreaterThan(0);
    }
}
```

`CommandRunner.Refusal` returns the message of a request the command should refuse. `TestModels.Change` changes the model to prepare a test. Keep Revit types out of `[Arguments]`: they load the Revit API before Revit starts, and every test fails with `Attempted to write protected memory`.

This works for commands that derive from `ModelCommand`. The older ones, with an event handler each, still need Revit's window, so they can only be tried from an AI client. What doesn't need Revit at all belongs in `commandset/Utils`, with a test in `tests/unit`.

## Development

### MCP Server

```bash
cd server
bun install
bun run typecheck
bun test
bun run build
```

`bun run build` writes `server/dist/azamcp-server.exe`. During development, `bun run start` runs the server straight from the source.

The tests run the server against a fake Revit plugin. To test a compiled server instead, set `AZAMCP_SERVER` to its path. When you add a tool, also list it in `server/src/tools/register.ts`.

### Revit Plugin + Command Set

Open `mcp-servers-for-revit.sln` in Visual Studio. The solution contains both the plugin and command set projects. Build configurations target Revit 2020-2026:

- **Revit 2020-2024**: .NET Framework 4.8 (`Release R20` through `Release R24`)
- **Revit 2025-2026**: .NET 8 (`Release R25`, `Release R26`)

Building the solution automatically assembles the complete deployable layout in `plugin/bin/AddIn <year> <config>/` - the command set is copied into the plugin's `Commands/` folder as part of the build.

## Project Structure

```
mcp-servers-for-revit/
├── mcp-servers-for-revit.sln    # Combined solution (plugin + commandset + tests)
├── command.json     # Command set manifest
├── server/          # MCP server (TypeScript) - tools exposed to AI clients
├── plugin/          # Revit add-in (C#) - named pipe bridge inside Revit
├── commandset/      # Command implementations (C#) - Revit API operations
├── tests/           # Integration tests (C#) - TUnit tests against live Revit
├── scripts/         # Installer, uninstaller and release script (PowerShell)
├── assets/          # Images for documentation
├── .github/         # CI/CD workflows, contributing guide, code of conduct
├── AGENTS.md        # Guide for AI agents: install, update, remove, use
├── LICENSE
└── README.md
```

## Releasing

A single `v*` tag drives the entire release. The [release workflow](.github/workflows/release.yml) automatically:

- Builds the Revit plugin + command set for Revit 2020-2026
- Creates a GitHub release with `AZAMCP-vX.Y.Z-Revit<year>.zip` assets
- Attaches `azamcp-server.exe`, `install.ps1` and `uninstall.ps1`
- Installs and removes the published release on a clean Windows

To create a release:

1. Run the bump script (updates `server/package.json` and `plugin/Properties/AssemblyInfo.cs`, then commits and tags):
   ```powershell
   ./scripts/release.ps1 -Version X.Y.Z
   ```

   A version such as `X.Y.Z-beta.1` is published as a prerelease. The installer only picks one by itself while there is no final release.

2. Push to trigger the workflow:
   ```bash
   git push origin main --tags
   ```

## Acknowledgements

This project is a fork of the work by the [mcp-servers-for-revit](https://github.com/mcp-servers-for-revit) team. The original repositories:

- [revit-mcp](https://github.com/mcp-servers-for-revit/revit-mcp) - MCP server
- [revit-mcp-plugin](https://github.com/mcp-servers-for-revit/revit-mcp-plugin) - Revit plugin
- [revit-mcp-commandset](https://github.com/mcp-servers-for-revit/revit-mcp-commandset) - Command set

Thank you to the original authors for creating the foundation that this project builds upon.

## License

[MIT](LICENSE). The AZA Sans and AZA Mono fonts in `plugin/UI/Fonts/` are under the SIL Open Font License; the AZA wordmark belongs to AZA and isn't covered by the MIT license.
