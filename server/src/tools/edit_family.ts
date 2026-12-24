import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FAMILY_HELP, familyContent, makeFamily } from "../utils/families.js";

export function registerEditFamilyTool(server: McpServer) {
  server.tool(
    "edit_family",
    "Change a family that is in the project: add, remove or rename parameters and types, change values and formulas, add or remove geometry, connectors, lines and texts. By default the original stays and the change goes to a copy with newName. Read the family first with get_family_definition. What you list is added to what the family has; to replace a form, remove its id and draw another. " +
      FAMILY_HELP,
    {
      family: z.string().describe("Name or id of the family"),
      newName: z.string().optional().describe("Name of the changed copy. Needed unless replaceOriginal"),
      replaceOriginal: z.boolean().optional().describe("Change the family itself and every piece of it in the project. Only if the user asked for that"),
      removeIds: z.array(z.number().int()).max(500).optional().describe("Ids from get_family_definition: forms, connectors, lines, texts, planes, dimensions. What depends on them goes too"),
      removeParameters: z.array(z.string()).max(200).optional(),
      removeTypes: z.array(z.string()).max(200).optional(),
      renameParameters: z.record(z.string()).optional().describe("New names by current name. The rest of the request uses the new ones"),
      renameTypes: z.record(z.string()).optional().describe("New names by current name"),
      ...familyContent,
    },
    async (args) => makeFamily("edit_family", args)
  );
}
