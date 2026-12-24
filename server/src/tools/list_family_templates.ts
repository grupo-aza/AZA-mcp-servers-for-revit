import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerListFamilyTemplatesTool(server: McpServer) {
  server.tool(
    "list_family_templates",
    "List the family templates installed with the user's Revit, which create_family starts from. The template decides what the family can be: free, on a wall, a door, a detail item, a tag.",
    {
      search: z.string().optional().describe("Only names that contain this text"),
    },
    async (args) => runRevitCommand("list_family_templates", args)
  );
}
