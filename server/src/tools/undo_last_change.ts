import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerUndoLastChangeTool(server: McpServer) {
  server.tool(
    "undo_last_change",
    "Undo the last change AZAMCP made to the open Revit model, then check in the model that it was taken back. Call it only when the user asks to undo. It refuses when the user or anything else changed the model afterwards, because Revit would undo that work instead. nextUndo names the change a further call would undo, or is null.",
    {},
    async () => runRevitCommand("undo_last_change", {})
  );
}
