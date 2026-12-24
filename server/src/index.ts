#!/usr/bin/env bun
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerTools } from "./tools/register.js";
import { listConnections } from "./utils/connectionInfo.js";
import { runRevitCommand } from "./utils/runRevitCommand.js";
import packageJson from "../package.json" with { type: "json" };

// Bundled at build time, so the version clients see always matches this build.
const { version } = packageJson;

// 创建服务器实例
const server = new McpServer({
  name: "azamcp",
  version,
});

// 启动服务器
async function main() {
  // 注册工具
  registerTools(server);

  // 连接到传输层
  const transport = new StdioServerTransport();
  await server.connect(transport);
  console.error(`AZAMCP server ${version} ready`);
}

/** Lets an installer, or the AI that ran it, test the way to Revit before any MCP client is set up. */
async function check() {
  const connections = listConnections();
  let connected = false;
  // With none, the command itself says what is missing.
  for (const revit of connections.length > 0 ? connections : [undefined]) {
    const result = await runRevitCommand("get_revit_status", {}, { skipQueue: true, revit });
    const text = result.content[0].text;
    // A picture of the dialog that blocks Revit is of no use in a terminal.
    console.log(result.isError ? text : JSON.stringify({ ...JSON.parse(text), image: undefined }, null, 2));
    connected ||= !result.isError;
  }

  console.log(connected ? "AZAMCP is connected to Revit." : "AZAMCP is not connected to Revit.");
  process.exit(connected ? 0 : 1);
}

const option = process.argv[2];
if (option === "--version") {
  console.log(version);
  process.exit(0);
}

(option === "--check" ? check() : main()).catch((error) => {
  console.error("Error starting the AZAMCP server:", error);
  process.exit(1);
});
