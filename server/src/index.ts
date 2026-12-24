#!/usr/bin/env bun
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerTools } from "./tools/register.js";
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

main().catch((error) => {
  console.error("Error starting the AZAMCP server:", error);
  process.exit(1);
});
