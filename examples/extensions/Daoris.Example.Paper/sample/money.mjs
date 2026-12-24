// The program behind the sample's tool. It speaks the paper protocol (../README.md), one JSON object a line, and logs to standard error.
import { readFile } from "node:fs/promises";
import { createInterface } from "node:readline";

const say = (line) => process.stdout.write(JSON.stringify(line) + "\n");
const tools = [{ name: "total", description: "Add up the last number of each line in a text file.",
  input: { type: "object", required: ["file"], properties: { file: { type: "string", description: "Its name in the folder you work in" } } } }];

for await (const line of createInterface({ input: process.stdin })) {
  const { id, list, tool, arguments: given } = JSON.parse(line);
  if (list) say({ id, tools });
  else if (tool === "total") {
    try {
      const amounts = (await readFile(given.file, "utf8")).split("\n").map((row) => row.match(/\d+(?:\.\d+)?(?=\D*$)/)?.[0]).filter(Boolean).map(Number);
      say({ id, text: `${amounts.length} amounts, ${amounts.reduce((sum, amount) => sum + amount, 0)} in all` });
    } catch (error) { say({ id, text: error.message, failed: true }); }
  } else if (tool) say({ id, text: `There is no tool ${tool}.`, failed: true });
}
