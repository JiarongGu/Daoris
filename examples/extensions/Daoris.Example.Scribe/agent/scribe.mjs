// A stand-in for another maker's agent. It speaks that maker's own protocol, one JSON object a line (README.md), and knows nothing of Daoris.
// No model answers: it outlines the text files it is told of. Anything it wants to log goes to standard error.
import { readFile, writeFile } from "node:fs/promises";
import { createInterface } from "node:readline";

const tell = (line) => process.stdout.write(JSON.stringify(line) + "\n");
const waiting = new Map();
let model, may = [], tools = new Set(), last = 0, turn;

// Say what it wants and wait for the word on it. Being stopped ends the wait.
function ask(line, id = String(++last)) {
  return new Promise((answer, stop) => {
    turn.signal.throwIfAborted();
    turn.signal.addEventListener("abort", () => stop(turn.signal.reason), { once: true });
    waiting.set(id, answer);
    tell({ ask: id, ...line });
  });
}

/** One act of its own: allowed first, then done and told. A refusal comes back as words. */
async function act(does, path, perform) {
  const id = String(++last), word = await ask({ does, path }, id);
  if (!word.ok) return { refused: word.text ?? "not allowed" };
  try {
    const text = await perform();
    tell({ did: id, text: text ?? `${path} is written` });
    return { text };
  } catch (error) {
    tell({ did: id, failed: true, text: error.message });
    return { refused: error.message };
  }
}

const named = (words) => [...new Set(words?.match(/[^\s"'`()[\]，。、；：（）「」《》]+\.(?:md|txt)\b/g))];
const outline = (path, text) => [`## ${path}`, `${text.trimEnd().split("\n").length} lines`, ...text.match(/^#+ .+$/gm)?.map((head) => `- ${head.replace(/^#+ /, "")}`) ?? []].join("\n");

async function work(say, before) {
  tell({ model });
  // The files may be named only in what was said before this maker took over.
  const files = named(say).length ? named(say) : named(before);
  if (!files.length) return tell({ text: "Which .md or .txt files shall I outline?" });
  const parts = [];
  for (const path of files) {
    const read = await act("read", path, () => readFile(path, "utf8"));
    if (read.refused) tell({ text: `I left out ${path}: ${read.refused}` });
    else parts.push(outline(path, read.text));
  }
  if (!parts.length) return;
  let result = parts.join("\n\n") + "\n", handed = {};
  if (may.includes("write")) {
    const written = await act("write", "outline.md", () => writeFile("outline.md", result));
    if (written.refused) tell({ text: `I hand the outline back in words: ${written.refused}` });
    else [result, handed] = [`The outline of ${files.join(", ")} is in outline.md.`, { files: ["outline.md"] }];
  }
  if (!tools.has("hand_back")) return tell({ text: result });
  const word = await ask({ tool: "hand_back", with: { result, ...handed } });
  tell({ text: word.ok ? "Handed back." : `It was not taken: ${word.text}` });
}

async function take(say, before) {
  turn = new AbortController();
  try {
    await work(say, before);
    tell({ end: "done" });
  } catch (error) { tell(turn.signal.aborted ? { end: "stopped" } : { end: "failed", why: error.message }); }
  waiting.clear();
  turn = undefined;
}

for await (const line of createInterface({ input: process.stdin })) {
  const heard = JSON.parse(line);
  if (heard.open) {
    ({ model, may } = heard.open);
    tools = new Set(heard.open.tools.map((tool) => tool.name));
    tell({ ready: true });
  } else if (heard.say !== undefined) take(heard.say, heard.before);
  else if (heard.stop) turn?.abort(new Error("stopped"));
  else if (heard.answer) waiting.get(heard.answer)?.(heard);
}
