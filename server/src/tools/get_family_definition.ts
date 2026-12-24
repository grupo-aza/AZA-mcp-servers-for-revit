import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetFamilyDefinitionTool(server: McpServer) {
  server.tool(
    "get_family_definition",
    "See what a family is made of: parameters with formulas and values, types, reference planes, dimensions, forms, connectors, lines, texts and nested families, in mm. Works on a family of the project, a template or an .rfa file; give one of the three. Use it before create_family with a door, window or other rich template, and before edit_family. Changes nothing.",
    {
      family: z.string().optional().describe("Name or id of a family in the project"),
      template: z.string().optional().describe("A name from list_family_templates"),
      file: z.string().optional().describe("Full path of an .rfa file"),
    },
    async (args) => runRevitCommand("get_family_definition", args, FILE_TIMEOUT)
  );
}
