# azamcp-server

MCP server for interacting with Autodesk Revit through AI assistants like Claude.

This is the MCP server of [AZAMCP](../README.md). It exposes Revit operations as tools that AI clients can call, and talks to the AZAMCP plugin inside Revit over a local TCP socket.

> [!NOTE]
> The AZAMCP plugin must be installed and connected in Revit. See the [project README](../README.md).

## Setup

The server is a single executable, `azamcp-server.exe`. The PC that runs Revit needs neither Node.js nor Bun.

To build it, install [Bun](https://bun.com) 1.4.5 or later on any computer (Windows, macOS or Linux) and run:

```bash
git clone https://github.com/grupo-aza/AZA-mcp-servers-for-revit.git
cd AZA-mcp-servers-for-revit/server
bun install
bun run build
```

Copy `server/dist/azamcp-server.exe` to the PC that runs Revit, for example to `C:\AZAMCP\`. The upstream `mcp-server-for-revit` package on npm can't be used instead: its 1.0.0 version is rejected by this plugin because it doesn't send the session token.

**Claude Code**

Run this in a **terminal** (not inside Claude Code):

```bash
claude mcp add azamcp -- "C:\AZAMCP\azamcp-server.exe"
```

**Claude Desktop**

Claude Desktop → Settings → Developer → Edit Config → `claude_desktop_config.json`:

```json
{
    "mcpServers": {
        "azamcp": {
            "command": "C:\\AZAMCP\\azamcp-server.exe"
        }
    }
}
```

If the old `mcp-server-for-revit` entry is there, remove it, or the tools will show up twice.

Restart Claude Desktop. When you see the hammer icon, the MCP server is connected.

Data saved with `store_project_data` and `store_room_data` stays in `%LOCALAPPDATA%\AZAMCP\revit-data.db`.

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
| `create_dimensions` | Create dimension annotations in the current view |
| `dimension_grids` | Add overall and bay-by-bay grid dimensions to the active plan view at chosen sides |
| `create_structural_framing_system` | Create a structural beam framing system |
| `delete_element` | Delete elements by ID |
| `operate_element` | Operate on elements (select, setColor, hide, etc.) |
| `set_element_parameters` | Write parameter values on elements or types and read them back |
| `color_elements` | Color elements based on a parameter value |
| `tag_all_walls` | Tag all walls in the current view |
| `tag_all_rooms` | Tag all rooms in the current view |
| `export_room_data` | Export all room data from the project |
| `list_schedules` | List the model's schedules and their columns |
| `get_schedule_data` | Read a schedule's rows as Revit displays them |
| `get_api_help` | Look up types and members in the running Revit version's API |
| `get_revit_status` | Say which dialog or command is keeping Revit from answering |
| `undo_last_change` | Undo AZAMCP's last change, if nothing else changed the model since |
| `store_project_data` | Store project metadata in local database |
| `store_room_data` | Store room metadata in local database |
| `query_stored_data` | Query stored project and room data |
| `send_code_to_revit` | Send C# code to Revit to execute |
| `say_hello` | Display a greeting dialog in Revit (connection test) |

## Development

```bash
cd server
bun install
bun run typecheck
bun test
bun run build
```

`bun run build` writes `server/dist/azamcp-server.exe`. During development, `bun run start` runs the server straight from the source.

The tests run the server against a fake Revit plugin. To test a compiled server instead, set `AZAMCP_SERVER` to its path. When you add a tool, also list it in `server/src/tools/register.ts`.

## License

[MIT](https://github.com/mcp-servers-for-revit/mcp-servers-for-revit/blob/main/LICENSE)
