import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetApiHelpTool(server: McpServer) {
  server.tool(
    "get_api_help",
    "Look up types, methods, properties and enum values in the API of the Revit version that is running, with exact signatures and obsolete notices. Read-only, and it answers even while Revit is busy. Use it before send_code_to_revit whenever you are not certain that a type or member exists, or what arguments it takes: the API changes between Revit versions. When nothing matches, it suggests similar names.",
    {
      query: z
        .string()
        .describe(
          "A type ('Wall'), a member of a type ('Wall.Create', inherited members included) or a member name on its own ('NewElbowFitting'). Not case-sensitive."
        ),
      filter: z
        .string()
        .optional()
        .describe(
          "When query is a type, list only members whose name contains this text, inherited ones included. Without it, only members the type itself declares are listed."
        ),
      maxMembers: z
        .number()
        .int()
        .min(1)
        .max(300)
        .default(80)
        .describe("Most members to list for each type"),
    },
    async (args) => runRevitCommand("get_api_help", args)
  );
}
