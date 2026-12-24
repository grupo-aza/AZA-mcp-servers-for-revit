import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetConnectorsTool(server: McpServer) {
  server.tool(
    "get_connectors",
    "List the connectors of plumbing fixtures, equipment, valves, boxes, fittings, pipes or conduits in Revit: position in mm, direction a pipe must leave in, diameter, system, and what is already connected. Call it before running pipes or conduits to an element. An element without connectors in the list has none in its family, so nothing can be connected to it.",
    {
      elementIds: z.array(z.number().int()).min(1).max(100).describe("Ids of the elements"),
    },
    async (args) => runRevitCommand("get_connectors", args)
  );
}
