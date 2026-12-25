import { useState } from "react";
import { Button } from "../core/foundation.ts";
import { CapabilityGate, CapabilityList, LiveStatus, PreviewFrame, PublishedFrame, StoragePanel, type Capability, type LiveStatusProps, type StoredEntry } from "../index.ts";
import { ago } from "./content.ts";
import { Part, useLog, wait } from "./shell.tsx";

/* 页面在沙箱里，自己存不了东西。它用 hostApp.call 开口，由这边决定给不给。 */
const bookPage = `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>借书登记</title>
<style>
  * { box-sizing: border-box; }
  body { margin: 0; padding: 28px; background: #fbfaf6; color: #2b2a26; font: 15px/1.6 system-ui, "Microsoft YaHei", sans-serif; }
  h1 { margin: 0 0 4px; font-size: 1.5em; } p { margin: 0 0 18px; color: #7d796e; }
  form { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 18px; }
  input { flex: 1 1 120px; min-width: 0; padding: 9px 12px; border: 1px solid #ddd8cb; border-radius: 10px; background: #fff; font: inherit; }
  button { padding: 9px 16px; border: 0; border-radius: 10px; background: #6f5b8c; color: #fff; font: inherit; cursor: pointer; }
  button.plain { background: #ece8dd; color: #2b2a26; }
  ul { display: grid; gap: 8px; margin: 0 0 18px; padding: 0; list-style: none; }
  li { display: flex; justify-content: space-between; padding: 11px 14px; border-radius: 10px; background: #fff; }
  li small { color: #7d796e; } output { display: block; min-height: 1.6em; color: #7d796e; }
</style>
</head>
<body>
<h1>借书登记</h1>
<p>谁借走了哪一本，记在这里。</p>
<form><input name="book" placeholder="书名" aria-label="书名" required><input name="who" placeholder="谁借的" aria-label="谁借的" required><button>记下来</button></form>
<ul></ul>
<button class="plain" type="button" id="ask">写一句催还的话</button>
<output></output>
<script>
  const list = document.querySelector("ul"), out = document.querySelector("output"), form = document.querySelector("form");
  const tell = (text) => { out.textContent = text; };
  async function draw() {
    try {
      const rows = await hostApp.call("storage.list");
      list.replaceChildren(...rows.map(([book, who]) => { const li = document.createElement("li"); const small = document.createElement("small"); small.textContent = who; li.append(book, small); return li; }));
      if (!rows.length) tell("还没有人借书。");
    } catch (problem) { tell(problem.message); }
  }
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const data = new FormData(form);
    try { await hostApp.call("storage.set", { key: data.get("book"), value: data.get("who") }); form.reset(); tell("记下来了。"); draw(); }
    catch (problem) { tell(problem.message); }
  });
  document.querySelector("#ask").addEventListener("click", async () => {
    tell("正在想…");
    try { tell(await hostApp.call("model.ask", "催还书，语气轻松")); } catch (problem) { tell(problem.message); }
  });
  draw();
</script>
</body>
</html>
`;

const wanted: readonly Capability[] = [
  { id: "storage", kind: "storage", label: "保存数据", detail: "记下谁借了哪本书，只存在这个应用里。", state: "ask", required: true },
  { id: "model", kind: "model", label: "请助手写话", detail: "点按钮时写一句催还的话，会用掉你的额度。", state: "ask" },
  { id: "connector", kind: "connector", label: "读取日历", detail: "看看约好还书的日子。", state: "ask" },
];

type Freshness = LiveStatusProps["state"];

export function AppsScene() {
  const log = useLog();
  const [capabilities, setCapabilities] = useState(wanted);
  const [decided, setDecided] = useState(false);
  const [run, setRun] = useState(0);
  const [entries, setEntries] = useState<readonly StoredEntry[]>([
    { id: "看不见的城市", label: "看不见的城市", scope: "mine", bytes: 42, updatedAt: ago(20), preview: "周然" },
    { id: "江村经济", label: "江村经济", scope: "mine", bytes: 36, updatedAt: ago(50), preview: "许青" },
  ]);
  const [fresh, setFresh] = useState<{ state: Freshness; at: number }>({ state: "stale", at: ago(7) });
  const [interval, setInterval] = useState("hour");

  const allowed = (id: string) => capabilities.find((item) => item.id === id)?.state === "allowed";
  const answer = async (name: string, input: unknown): Promise<unknown> => {
    log("onCall", `${name}${input === undefined ? "" : ` ${JSON.stringify(input)}`}`);
    if (name === "storage.list" || name === "storage.set") {
      if (!allowed("storage")) throw new Error("还没有允许这个应用保存数据。");
      if (name === "storage.list") return entries.map((entry) => [entry.label, entry.preview ?? ""]);
      // 页面给来的东西先验过，再收下。
      const { key, value } = (typeof input === "object" && input !== null ? input : {}) as { key?: unknown; value?: unknown };
      if (typeof key !== "string" || typeof value !== "string" || !key.trim() || key.length > 60 || value.length > 60) throw new Error("书名和名字都要填，各不超过 60 个字。");
      setEntries((old) => [{ id: key, label: key, scope: "mine", bytes: new Blob([key, value]).size + 20, updatedAt: Date.now(), preview: value }, ...old.filter((entry) => entry.id !== key)]);
      return true;
    }
    if (name === "model.ask") {
      if (!allowed("model")) throw new Error("还没有允许这个应用使用助手。");
      await wait(700);
      return "书在你那里过得好吗？要是看完了，它有点想家。（本地示例写好的回答）";
    }
    throw new Error("这里没有这项能力。");
  };
  const refresh = async () => {
    log("onRefresh");
    setFresh((old) => ({ ...old, state: "refreshing" }));
    await wait(1100);
    setFresh({ state: "fresh", at: Date.now() });
  };

  return (
    <div className="du-artifacts-demo-stack">
      <Part title="分享出去的应用" note="第一次打开先问要不要给它这些能力。允许之后，页面里的登记、催还都真的能用，右边看得到它存了什么。"
        tools={<Button size="sm" variant="ghost" icon="undo" onClick={() => { setDecided(false); setCapabilities(wanted); }}>回到第一次打开</Button>}>
        <div className="du-artifacts-demo-app">
          <PublishedFrame title="借书登记" by={{ name: "周然", kind: "person" }} at={ago(48)} about="读书会用的小登记表，借走就写一笔。" unverified
            onRemix={async () => { log("onRemix"); await wait(500); }} onReport={() => log("onReport")} onOpenHome={() => log("onOpenHome")}>
            {decided
              ? <PreviewFrame key={capabilities.map((item) => item.state).join()} html={bookPage} title="借书登记" reloads={run} onCall={answer} onEvent={(event) => { if (event.type === "error") log("onEvent · error", event.message); }} />
              : (
                <CapabilityGate title="借书登记" icon="book" capabilities={capabilities}
                  onDecide={async (decisions, remember) => {
                    log("onDecide", `${JSON.stringify(decisions)}${remember ? "，记住" : ""}`);
                    await wait(300);
                    setCapabilities((old) => old.map((item) => ({ ...item, state: decisions[item.id] ? "allowed" : "denied", ...(decisions[item.id] ? { lastUsed: Date.now() } : {}) })));
                    setDecided(true);
                  }} onCancel={() => log("onCancel", "先不打开")} />
              )}
          </PublishedFrame>
          <div className="du-artifacts-demo-aside">
            <h3>它能用什么</h3>
            <CapabilityList capabilities={capabilities} onReset={() => { log("onReset"); setCapabilities(wanted); setDecided(false); }}
              onChange={async (capability, on) => { log("onChange", `${capability.label}：${on ? "允许" : "不允许"}`); await wait(200); setCapabilities((old) => old.map((item) => (item.id === capability.id ? { ...item, state: on ? "allowed" : "denied" } : item))); setDecided(true); }} />
            <h3>它存了什么</h3>
            <StoragePanel entries={entries} quota={1024} onOpen={(entry) => log("onOpen", entry.label)}
              onDelete={async (entry) => { log("onDelete", entry.label); await wait(200); setEntries((old) => old.filter((item) => item.id !== entry.id)); setRun((old) => old + 1); }}
              onClear={async (scope) => { log("onClear", scope); await wait(300); setEntries((old) => old.filter((item) => item.scope !== scope)); setRun((old) => old + 1); }}
              onExport={() => log("onExport", `${entries.length} 条`)} />
          </div>
        </div>
      </Part>

      <Part title="会自己更新的产物" note="数据取自外面时，说清楚是什么时候的、哪一处没取来。">
        <div className="du-artifacts-demo-live">
          <LiveStatus state={fresh.state} at={fresh.at} onRefresh={refresh} interval={interval} onIntervalChange={(next) => { log("onIntervalChange", next); setInterval(next); }}
            intervals={[{ value: "never", label: "不自动更新" }, { value: "hour", label: "每小时" }, { value: "day", label: "每天早上" }]}
            sources={[{ id: "calendar", label: "日历", icon: "calendar", at: fresh.at }, { id: "sheet", label: "报名表", icon: "table", at: ago(30), problem: "登录过期了，显示的是上次的内容" }]} />
          <LiveStatus state="fresh" at={ago(0.05)} />
          <LiveStatus state="failed" at={ago(26)} onRefresh={() => { throw new Error("还是没取来，示例里它总是失败"); }} />
          <LiveStatus state="paused" at={ago(200)} />
        </div>
      </Part>
    </div>
  );
}
