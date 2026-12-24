import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { POINTS_HELP } from "../utils/annotation.js";
import { modelPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateTextNotesTool(server: McpServer) {
  server.tool(
    "create_text_notes",
    `Write text notes in a view or sheet. ${POINTS_HELP}`,
    {
      viewId: z.number().int().optional().describe("Default: the open view"),
      notes: z
        .array(
          z.object({
            text: z.string().min(1).describe("Line breaks start a new paragraph"),
            position: modelPoint.describe("Top of the text, at its left, middle or right according to align"),
            typeId: z.number().int().optional().describe("From list_annotation_types with include text. Default: the project's"),
            width: z.number().positive().optional().describe("Width to wrap the text at, in mm on paper. Default: no wrapping"),
            align: z.enum(["left", "center", "right"]).optional(),
            rotation: z.number().optional().describe("Degrees, counterclockwise"),
          })
        )
        .min(1)
        .max(200),
    },
    async (args) => runRevitCommand("create_text_notes", args)
  );
}
