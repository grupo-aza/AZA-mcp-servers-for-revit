import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerChangeElementTypeTool(server: McpServer) {
  server.tool(
    "change_element_type",
    "Swap elements to another type, such as another wall type, door size or tag style. If the type doesn't suit an element, the reply lists the ones that do. Find types with get_available_family_types.",
    {
      elementIds: z.array(z.number().int()).min(1).max(1000),
      typeId: z.number().int().describe("Id of the new type"),
    },
    async (args) => runRevitCommand("change_element_type", args)
  );
}
