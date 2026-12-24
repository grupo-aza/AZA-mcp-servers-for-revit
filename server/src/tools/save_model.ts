import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSaveModelTool(server: McpServer) {
  server.tool(
    "save_model",
    "Save the open model to its file, like Ctrl+S. Only when the user asks for it: it also saves what they were still trying out. It doesn't synchronize with a central model.",
    {},
    async () => runRevitCommand("save_model", {}, FILE_TIMEOUT)
  );
}
