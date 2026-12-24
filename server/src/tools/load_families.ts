import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerLoadFamiliesTool(server: McpServer) {
  server.tool(
    "load_families",
    "Load family files (.rfa) from this computer into the project. Returns each family's types, with the ids that the creation tools take.",
    {
      files: z.array(z.string()).min(1).max(100).describe("Full paths of the .rfa files"),
      ifLoaded: z
        .enum(["keep", "update", "updateWithValues"])
        .optional()
        .describe(
          "When the project already has a family of that name: keep it (default), update it and keep the project's type values, or update it with the file's values. Updating changes every element of that family"
        ),
    },
    async (args) => runRevitCommand("load_families", args, FILE_TIMEOUT)
  );
}
