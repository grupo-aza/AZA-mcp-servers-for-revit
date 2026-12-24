import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

const color = z.object({
  r: z.number().int().min(0).max(255),
  g: z.number().int().min(0).max(255),
  b: z.number().int().min(0).max(255),
});

export function registerSetViewFiltersTool(server: McpServer) {
  server.tool(
    "set_view_filters",
    "Create or change view filters, and show what they catch in another color, transparent, halftone or hidden: for example, one color per pipe system. Unlike color_elements, new elements get the look too. A filter that exists is found by name and only changes in what is given. If a view's template controls its filters, apply them to the template.",
    {
      filters: z
        .array(
          z.object({
            name: z.string(),
            categories: z.array(z.string()).optional().describe("Names as shown in Revit, or built-in names such as OST_PipeCurves. Needed for a new filter"),
            rules: z
              .array(
                z.object({
                  parameter: z.string().describe("Name in Revit's language, or built-in name. All the categories must have it"),
                  operator: z.enum(["equals", "notEquals", "greater", "greaterOrEqual", "less", "lessOrEqual", "contains", "notContains", "beginsWith", "endsWith", "hasValue", "hasNoValue"]),
                  value: z
                    .union([z.string(), z.number(), z.boolean()])
                    .optional()
                    .describe("Numbers in the unit the project shows. For system types, levels and the like, the name some element shows, or an id"),
                })
              )
              .optional()
              .describe("Replaces the rules it has. Without rules, a new filter catches the whole categories"),
            match: z.enum(["all", "any"]).optional().describe("Whether all rules must be met (default) or one is enough"),
            lineColor: color.optional(),
            fillColor: color.optional().describe("Solid fill on surfaces and cuts"),
            lineWeight: z.number().int().min(1).max(16).optional(),
            transparency: z.number().int().min(0).max(100).optional(),
            halftone: z.boolean().optional(),
            visible: z.boolean().optional().describe("false hides what the filter catches"),
            remove: z.boolean().optional().describe("Take the filter off the views. It stays in the model"),
          })
        )
        .min(1)
        .max(50),
      viewIds: z.array(z.number().int()).optional().describe("Views or view templates to apply them to. Without it, the filters are only created or changed"),
    },
    async (args) => runRevitCommand("set_view_filters", args)
  );
}
