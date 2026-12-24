import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FAMILY_HELP, familyContent, makeFamily } from "../utils/families.js";

export function registerCreateFamilyTool(server: McpServer) {
  server.tool(
    "create_family",
    "Create a Revit family from a template: parametric 3D pieces, plumbing pieces with connectors, doors and windows, detail items and symbols. Saves the .rfa and loads it into the open project; returns the type ids that the creation tools take. For parametric sizes: declare the parameters, list them in sizes, and draw the faces exactly on those planes. Doors, windows and other templates bring their own planes and parameters: read them first with get_family_definition. " +
      FAMILY_HELP,
    {
      name: z.string().describe("Name of the family and its file. It can't exist in the project yet"),
      template: z.string().describe("A name from list_family_templates, in the language of the user's Revit, such as 'Modelo genérico métrico'"),
      ...familyContent,
    },
    async (args) => makeFamily("create_family", args)
  );
}
