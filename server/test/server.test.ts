import { afterAll, beforeAll, expect, test } from "bun:test";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";
import fs from "fs";
import net from "net";
import os from "os";
import path from "path";
import packageJson from "../package.json" with { type: "json" };
import { rehearsableTools, toolRegistrations } from "../src/tools/register.js";

// Runs the real server over stdio against a fake Revit plugin.
// Set AZAMCP_SERVER to a compiled executable to test that instead of the source.
const executable = process.env.AZAMCP_SERVER;
const serverCommand = executable
  ? [executable]
  : [process.execPath, path.join(import.meta.dir, "..", "src", "index.ts")];
const TOKEN = "session-token";
const LARGE_TEXT = "ção-é-漢字-".repeat(60_000);

const appData = fs.mkdtempSync(path.join(os.tmpdir(), "azamcp-test-"));
const connectionFile = path.join(appData, "AZAMCP", "connection.json");
const requests: { method: string; auth?: string; length: number }[] = [];

let releaseStuckCommand: (() => void) | undefined;
let plugin: net.Server;
let port: number;
let client: Client;
let transport: StdioClientTransport;

function writeConnection(token: string, toPort = port) {
  fs.mkdirSync(path.dirname(connectionFile), { recursive: true });
  fs.writeFileSync(connectionFile, JSON.stringify({ port: toPort, token }));
}

function reply(request: any) {
  if (request.auth !== TOKEN) {
    return { error: { code: -32001, message: "Unauthorized" } };
  }
  if (request.method === "get_view_image") {
    return { result: { view: { name: "Térreo" }, width: 10, height: 5, image: "iVBORw0KGgo=" } };
  }
  if (request.method === "dry_run:delete_element") {
    return { result: { Success: true, modelChanges: { dryRun: true, deleted: { count: 2 } } } };
  }
  if (request.method === "dry_run:create_level") {
    return { result: { success: true } };
  }
  if (request.method === "dimension_grids") {
    return { result: { Success: false, Message: "The active view is not a plan" } };
  }
  if (request.method === "get_revit_status") {
    return { result: { state: "waiting_for_dialog", openDialog: { title: "Revit", buttons: ["OK"] }, image: "iVBORw0KGgo=" } };
  }
  if (request.method === "send_code_to_revit" && request.params.transactionMode === "none") {
    return { result: { success: true, revitMessages: { warnings: [], errors: ["Can't keep elements joined."], dialogs: [] } } };
  }
  return { result: { text: LARGE_TEXT } };
}

async function call(name: string, args: Record<string, unknown> = {}) {
  const result: any = await client.callTool({ name, arguments: args });
  return { isError: result.isError === true, text: result.content[0].text as string };
}

beforeAll(async () => {
  plugin = net.createServer((socket) => {
    let buffer = "";
    socket.setEncoding("utf8");
    socket.on("error", () => {});
    socket.on("data", (chunk) => {
      buffer += chunk;
      let end: number;
      while ((end = buffer.indexOf("\n")) >= 0) {
        const line = buffer.slice(0, end);
        buffer = buffer.slice(end + 1);
        const request = JSON.parse(line);
        requests.push({ method: request.method, auth: request.auth, length: line.length });
        if (request.method === "export_room_data") {
          // Revit stuck on a dialog: the reply only comes when the test lets it through.
          releaseStuckCommand = () =>
            socket.write(JSON.stringify({ jsonrpc: "2.0", id: request.id, result: {} }) + "\n");
          continue;
        }

        const bytes = Buffer.from(
          JSON.stringify({ jsonrpc: "2.0", id: request.id, ...reply(request) }) + "\n"
        );
        // An odd chunk size splits multi-byte characters across packets.
        for (let i = 0; i < bytes.length; i += 8191) {
          socket.write(bytes.subarray(i, i + 8191));
        }
      }
    });
  });
  await new Promise<void>((resolve) => plugin.listen(0, "127.0.0.1", resolve));
  port = (plugin.address() as net.AddressInfo).port;
  writeConnection(TOKEN);

  transport = new StdioClientTransport({
    command: serverCommand[0],
    args: serverCommand.slice(1),
    env: { ...(process.env as Record<string, string>), LOCALAPPDATA: appData },
    stderr: "ignore",
  });
  client = new Client({ name: "test", version: "1.0.0" });
  await client.connect(transport);
});

afterAll(async () => {
  await client?.close();
  plugin?.close();
  fs.rmSync(appData, { recursive: true, force: true });
});

test("lists every tool", async () => {
  const { tools } = await client.listTools();
  expect(tools).toHaveLength(toolRegistrations.length);
});

test("sends the session token and keeps a large reply intact", async () => {
  const result = await call("get_current_view_info");
  expect(requests.at(-1)?.auth).toBe(TOKEN);
  expect(result.isError).toBe(false);
  expect(result.text).toContain(LARGE_TEXT);
});

test("sends a large request whole", async () => {
  await call("send_code_to_revit", { code: "// " + "x".repeat(200_000) });
  expect(requests.at(-1)?.length).toBeGreaterThan(200_000);
});

test("reports a failed command as an error", async () => {
  const result = await call("dimension_grids", { verticalGridsAt: "top", horizontalGridsAt: "left" });
  expect(result.isError).toBe(true);
});

test("reports a rejected token", async () => {
  writeConnection("stale-token");
  const result = await call("get_current_view_info");
  writeConnection(TOKEN);
  expect(result.isError).toBe(true);
  expect(result.text).toContain("Unauthorized");
});

test("reports that Revit is not listening", async () => {
  const closed = net.createServer();
  await new Promise<void>((resolve) => closed.listen(0, "127.0.0.1", resolve));
  const closedPort = (closed.address() as net.AddressInfo).port;
  await new Promise((resolve) => closed.close(resolve));

  writeConnection(TOKEN, closedPort);
  const result = await call("get_current_view_info");
  writeConnection(TOKEN);
  expect(result.isError).toBe(true);
  expect(result.text).toContain("Could not connect to Revit");
});

test("answers get_revit_status while another command is stuck", async () => {
  const stuck = call("export_room_data");
  while (!releaseStuckCommand) {
    await Bun.sleep(20);
  }
  const status = await Promise.race([call("get_revit_status"), Bun.sleep(3000).then(() => undefined)]);
  releaseStuckCommand();
  await stuck;
  expect(status?.isError).toBe(false);
});

test("rehearses a change without sending the real command", async () => {
  const before = requests.length;
  const rehearsal = await call("delete_element", { elementIds: [1], dryRun: true });
  expect(rehearsal.isError).toBe(false);
  expect(rehearsal.text).toStartWith("REHEARSAL");
  expect(requests.slice(before).map((request) => request.method)).toEqual(["dry_run:delete_element"]);

  await call("delete_element", { elementIds: [1] });
  expect(requests.at(-1)?.method).toBe("delete_element");
});

test("warns when Revit does not confirm a rehearsal", async () => {
  const result = await call("create_level", { data: [{ name: "Térreo", elevation: 0 }], dryRun: true });
  expect(requests.at(-1)?.method).toBe("dry_run:create_level");
  expect(result.isError).toBe(true);
  expect(result.text).toContain("didn't confirm");
});

test("offers dryRun only on tools that change the model", async () => {
  const { tools } = await client.listTools();
  const withDryRun = tools.filter((tool) => "dryRun" in (tool.inputSchema.properties ?? {}));
  expect(withDryRun).toHaveLength(rehearsableTools.size);
  expect(withDryRun.map((tool) => tool.name)).not.toContain("get_current_view_info");
});

test("returns a view as an image, not as text", async () => {
  const result: any = await client.callTool({ name: "get_view_image", arguments: {} });
  expect(result.content[0]).toEqual({ type: "image", data: "iVBORw0KGgo=", mimeType: "image/png" });
  expect(result.content[1].text).toContain("Térreo");
  expect(result.content[1].text).not.toContain("iVBORw0KGgo=");
});

test("shows the dialog that blocks Revit as text and an image", async () => {
  const result: any = await client.callTool({ name: "get_revit_status", arguments: {} });
  expect(result.content[0].text).toContain("waiting_for_dialog");
  expect(result.content[0].text).not.toContain("iVBORw0KGgo=");
  expect(result.content[1]).toEqual({ type: "image", data: "iVBORw0KGgo=", mimeType: "image/png" });
});

test("reports code whose transaction Revit rolled back as an error", async () => {
  const { isError, text } = await call("send_code_to_revit", { code: "return null;", transactionMode: "none" });
  expect(isError).toBe(true);
  expect(text).toContain("Can't keep elements joined.");
});

test("stores and updates projects and rooms in the user's app data", async () => {
  await call("store_project_data", { project_name: "Edifício São João", author: "AZA" });
  await call("store_project_data", { project_name: "Edifício São João", client_name: "Cliente" });
  const rooms = await call("store_room_data", {
    project_name: "Edifício São João",
    rooms: [
      { room_id: "1", room_name: "Sala", area: 12.5 },
      { room_id: "2", room_name: "Cozinha" },
    ],
  });
  expect(rooms.isError).toBe(false);

  const stats = JSON.parse((await call("query_stored_data", { query_type: "stats" })).text);
  expect(stats.data).toEqual({ total_projects: 1, total_rooms: 2 });

  const stored = JSON.parse((await call("query_stored_data", { query_type: "all_rooms" })).text);
  expect(stored.data[0]).toMatchObject({ project_name: "Edifício São João", room_name: "Sala", area: 12.5 });
  expect(fs.existsSync(path.join(appData, "AZAMCP", "revit-data.db"))).toBe(true);
});

test("checks the way to Revit without an AI client", async () => {
  const run = async (option: string) => {
    const child = Bun.spawn([...serverCommand, option], {
      stdout: "pipe",
      env: { ...process.env, LOCALAPPDATA: appData },
    });
    return { text: await new Response(child.stdout).text(), code: await child.exited };
  };

  expect((await run("--version")).text.trim()).toBe(packageJson.version);
  expect((await run("--check")).code).toBe(0);
  writeConnection(TOKEN, 1);
  const failed = await run("--check");
  writeConnection(TOKEN);
  expect(failed.code).toBe(1);
  expect(failed.text).toContain("Conectar");
});

test("exits when the AI client goes away", async () => {
  const child = Bun.spawn(serverCommand, {
    stdin: "pipe",
    stdout: "ignore",
    stderr: "ignore",
    env: { ...process.env, LOCALAPPDATA: appData },
  });
  await Bun.sleep(300);
  child.stdin.end();
  const outcome = await Promise.race([child.exited, Bun.sleep(3000).then(() => "still running")]);
  child.kill();
  expect(outcome).toBe(0);
});
