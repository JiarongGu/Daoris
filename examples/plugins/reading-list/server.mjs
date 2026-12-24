// The program behind the plugin's tools. It speaks MCP: one JSON object a line on standard input and output.
// Anything it wants to log goes to standard error. It needs nothing beside Node.
import { mkdir, readFile, rename, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { createInterface } from "node:readline";

// The folder Daoris keeps for this plugin. It goes when the plugin is removed.
const folder = process.env.PLUGIN_DATA;
if (!folder) {
  console.error("PLUGIN_DATA names no folder to keep the list in.");
  process.exit(1);
}
const file = join(folder, "list.json");

// Each conversation runs a program of its own, so the file is read again for every call.
async function read() {
  try { return JSON.parse(await readFile(file, "utf8")); }
  catch (error) { if (error.code === "ENOENT") return []; throw error; }
}
async function write(list) {
  await mkdir(folder, { recursive: true });
  const next = `${file}.${process.pid}`;
  await writeFile(next, JSON.stringify(list, null, 2));
  await rename(next, file);
}

const text = (description) => ({ type: "string", description });
const tools = {
  add: {
    description: "Put something on the person's reading list, with a word on why it is there.",
    inputSchema: { type: "object", required: ["title"], properties: { title: text("What to read"), why: text("Why it is on the list") } },
    async run({ title, why }) {
      if (typeof title !== "string" || !title.trim()) throw new Error("Give a title.");
      const list = await read();
      if (list.some((entry) => entry.title === title)) return `${title} is on the list already.`;
      await write([...list, { title, why, since: new Date().toISOString().slice(0, 10) }]);
      return `Added ${title}. The list holds ${list.length + 1}.`;
    },
  },
  show: {
    description: "The person's reading list, the oldest first.",
    inputSchema: { type: "object", properties: {} },
    annotations: { readOnlyHint: true },
    async run() {
      const list = await read();
      return list.length ? list.map(({ title, why, since }) => `${since}  ${title}${why ? ` (${why})` : ""}`).join("\n") : "The list is empty.";
    },
  },
  remove: {
    description: "Take something off the reading list for good.",
    inputSchema: { type: "object", required: ["title"], properties: { title: text("Its title as the list has it") } },
    // Daoris starts this one on "ask", so the person sees it first.
    annotations: { destructiveHint: true },
    async run({ title }) {
      const list = await read(), kept = list.filter((entry) => entry.title !== title);
      if (kept.length === list.length) throw new Error(`${title} is not on the list.`);
      await write(kept);
      return `Removed ${title}.`;
    },
  },
};

async function answer(method, params) {
  switch (method) {
    case "initialize":
      return { protocolVersion: params.protocolVersion, capabilities: { tools: {} }, serverInfo: { name: "reading-list", version: "1.0.0" } };
    case "ping":
      return {};
    case "tools/list":
      return { tools: Object.entries(tools).map(([name, { run, ...tool }]) => ({ name, ...tool })) };
    case "tools/call": {
      const tool = Object.hasOwn(tools, params.name) ? tools[params.name] : undefined;
      if (!tool) throw Object.assign(new Error(`There is no tool ${params.name}.`), { code: -32602 });
      // A tool that could not do its work says so in its answer. The agent reads why.
      try { return { content: [{ type: "text", text: await tool.run(params.arguments ?? {}) }] }; }
      catch (error) { return { content: [{ type: "text", text: error.message }], isError: true }; }
    }
    default:
      throw Object.assign(new Error(`There is no method ${method}.`), { code: -32601 });
  }
}

const say = (message) => process.stdout.write(JSON.stringify({ jsonrpc: "2.0", ...message }) + "\n");

// One call after another, so two additions cannot overwrite each other. The program ends when its input does.
for await (const line of createInterface({ input: process.stdin })) {
  if (!line.trim()) continue;
  const { id, method, params = {} } = JSON.parse(line);
  if (id === undefined || method === undefined) continue; // a notification, or an answer to nothing it asked
  try { say({ id, result: await answer(method, params) }); }
  catch (error) { say({ id, error: { code: error.code ?? -32603, message: error.message } }); }
}
