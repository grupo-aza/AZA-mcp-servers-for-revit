import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetViewTemplatesTool(server: McpServer) {
  server.tool(
    "set_view_templates",
    "Create view templates from views, rename them, choose which settings they control, and apply them. The reply lists the settings each one controls and the views that use it; send only templateId to see that. To change a setting's value, use set_view_properties or set_view_filters with the template's id: it changes every view that uses the template.",
    {
      templates: z
        .array(
          z.object({
            templateId: z.number().int().optional().describe("Template to change, from list_views with include templates"),
            fromViewId: z.number().int().optional().describe("To create one: the view to take the settings from, or a template to copy"),
            name: z.string().optional().describe("Needed for a new one"),
            controls: z
              .array(z.string())
              .optional()
              .describe("The only settings it controls, by the name shown in Revit or the built-in one, such as VIEW_SCALE. A wrong name lists the right ones"),
            release: z.array(z.string()).optional().describe("Settings it stops controlling, left to each view"),
            applyTo: z.array(z.number().int()).optional().describe("Views that get this template"),
          })
        )
        .min(1)
        .max(50),
    },
    async (args) => runRevitCommand("set_view_templates", args)
  );
}
