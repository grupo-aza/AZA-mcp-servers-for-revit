import { expect, test } from "bun:test";
import fs from "fs";
import path from "path";
import { toolRegistrations } from "../src/tools/register.js";

test("every tool file is registered", () => {
  const folder = path.join(import.meta.dir, "..", "src", "tools");
  const exported = fs
    .readdirSync(folder)
    .filter((file) => file !== "register.ts")
    .flatMap((file) => {
      const source = fs.readFileSync(path.join(folder, file), "utf8");
      return [...source.matchAll(/^export function (register\w+)/gm)].map((match) => match[1]);
    });

  expect(toolRegistrations.map((register) => register.name).sort()).toEqual(exported.sort());
});
