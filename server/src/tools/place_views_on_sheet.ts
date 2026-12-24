import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerPlaceViewsOnSheetTool(server: McpServer) {
  server.tool(
    "place_views_on_sheet",
    "Put views and schedules on a sheet, or move views that are already on it. Returns the area each one takes up, in mm, and whether it fits on the title block. Use those areas to fix overlaps, then check with get_view_image on the sheet. A view can be on one sheet only; legends and schedules can be on several.",
    {
      sheetId: z.number().int(),
      views: z
        .array(
          z.object({
            viewId: z.number().int(),
            x: z.number().optional().describe("In mm on the sheet: the middle of a view, or the left edge of a schedule. Omit x and y for the middle of the sheet"),
            y: z.number().optional().describe("In mm on the sheet: the middle of a view, or the top edge of a schedule"),
          })
        )
        .min(1)
        .max(50),
    },
    async (args) => runRevitCommand("place_views_on_sheet", args)
  );
}
