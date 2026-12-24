import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSaveModelCopyTool(server: McpServer) {
  server.tool(
    "save_model_copy",
    "Copy the model's file, for instance before a large change. The user stays in the original. The copy has what was last saved, so it refuses when there are unsaved changes unless saveFirst is true.",
    {
      path: z
        .string()
        .optional()
        .describe("Full path of the new .rvt file, which can't exist yet. Default: in a folder 'Exportados' beside the model, with the date and time in the name"),
      saveFirst: z.boolean().optional().describe("Save the open model before copying it. Only if the user agreed"),
    },
    async (args) => runRevitCommand("save_model_copy", args, FILE_TIMEOUT)
  );
}
