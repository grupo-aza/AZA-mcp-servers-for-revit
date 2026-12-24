import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerListAnnotationTypesTool(server: McpServer) {
  server.tool(
    "list_annotation_types",
    "List the text types, line styles, filled region types, tags and dimension types loaded in the model. Prefer the project's own styles when annotating.",
    {
      include: z
        .array(z.enum(["text", "lineStyles", "filledRegions", "tags", "dimensions"]))
        .optional()
        .describe("What to list. Default: all"),
      search: z.string().optional().describe("Only items whose name, or category for tags, contains this text"),
      limit: z.number().int().min(1).max(1000).optional().describe("Most items per list (default 100). 'total' says how many there are"),
      startIndex: z.number().int().min(0).optional().describe("Where to start, to continue a long list: the 'nextStart' of the previous reply"),
    },
    async (args) => runRevitCommand("list_annotation_types", args)
  );
}
