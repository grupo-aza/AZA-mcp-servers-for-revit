import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetRevitStatusTool(server: McpServer) {
  server.tool(
    "get_revit_status",
    "Find out why Revit isn't answering: which dialog is open and blocking it (title, text and buttons), or which command is still running. It answers even while Revit is stuck. Call it whenever a command times out, and tell the user which window to close. lastMessageFromRevit is the last message Revit showed, which may belong to an earlier dialog.",
    {},
    async () => runRevitCommand("get_revit_status", {}, { skipQueue: true })
  );
}
