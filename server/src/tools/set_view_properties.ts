import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetViewPropertiesTool(server: McpServer) {
  server.tool(
    "set_view_properties",
    "Change the name, scale, detail level, template, crop or visible categories of views. A view template locks the settings it controls: change them in the template, or remove the template first if the user agrees.",
    {
      viewIds: z.array(z.number().int()).min(1).max(200),
      name: z.string().optional().describe("New name. Only with a single view"),
      scale: z.number().int().min(1).max(24000).optional().describe("50 for 1:50"),
      detailLevel: z.enum(["coarse", "medium", "fine"]).optional(),
      templateId: z.number().int().optional().describe("View template to apply, from list_views with include templates"),
      removeTemplate: z.boolean().optional(),
      cropActive: z.boolean().optional().describe("Whether the view is cut at its crop region"),
      cropVisible: z.boolean().optional().describe("Whether the crop region's outline shows"),
      hideCategories: z.array(z.string()).optional().describe("Names as shown in Revit, or built-in names such as OST_Furniture"),
      showCategories: z.array(z.string()).optional().describe("Categories to make visible again"),
    },
    async (args) => runRevitCommand("set_view_properties", args)
  );
}
