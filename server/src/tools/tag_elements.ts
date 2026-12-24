import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerTagElementsTool(server: McpServer) {
  server.tool(
    "tag_elements",
    "Tag elements of any category in a view: pipes, fixtures, doors, equipment, rooms and so on. Elements that are hidden in the view, already tagged or have no tag loaded are skipped, with the reason. Check for overlaps with get_view_image.",
    {
      elementIds: z.array(z.number().int()).min(1).max(1000),
      viewId: z.number().int().optional().describe("Default: the open view. A 3D view must be locked"),
      tagTypeId: z.number().int().optional().describe("From list_annotation_types with include tags. Default: the category's tag"),
      leader: z.boolean().optional().describe("Draw a line from the tag to the element (default false)"),
      vertical: z.boolean().optional().describe("Turn the tag to read upwards"),
      offsetRight: z.number().optional().describe("Distance from the element's middle to the tag, to the right in the view, in mm of the model"),
      offsetUp: z.number().optional().describe("The same, upwards in the view"),
      tagAgain: z.boolean().optional().describe("Also tag elements that already have a tag in the view"),
    },
    async (args) => runRevitCommand("tag_elements", args)
  );
}
