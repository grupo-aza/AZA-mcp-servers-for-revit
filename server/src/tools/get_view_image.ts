import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetViewImageTool(server: McpServer) {
  server.tool(
    "get_view_image",
    "See the Revit model: returns a picture of a view or sheet. Without arguments, it is the view the user has open. With elementIds, it is a temporary 3D view cut around those elements, which is the way to check what you have just created or changed. Nothing stays in the project. Measure with the data tools, not from the picture.",
    {
      viewId: z.number().int().optional().describe("Id of the view or sheet"),
      viewName: z.string().optional().describe("Name of the view, or name or number of the sheet, when the id isn't known"),
      elementIds: z
        .array(z.number().int())
        .max(500)
        .optional()
        .describe("Show these elements and what is within 500 mm of them in 3D, instead of an existing view"),
      onlyVisibleArea: z
        .boolean()
        .default(false)
        .describe("Only the area of the open view that is on the user's screen, e.g. when they say 'look at this here'"),
      pixels: z
        .number()
        .int()
        .min(256)
        .max(3000)
        .default(1568)
        .describe("Length of the longer side. Raise it only to read small text"),
    },
    async (args) => {
      const result = await runRevitCommand("get_view_image", args);
      if (result.isError) {
        return result;
      }

      const { image, ...details } = JSON.parse(result.content[0].text);
      return {
        content: [
          { type: "image" as const, data: image, mimeType: "image/png" },
          { type: "text" as const, text: JSON.stringify(details, null, 2) },
        ],
      };
    }
  );
}
