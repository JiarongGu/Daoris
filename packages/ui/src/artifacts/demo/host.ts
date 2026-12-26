import { useEffect, useMemo, useState } from "react";
import type { Annotation, ArtifactStatus, ArtifactVersion, ContentTarget, ControlValues, Revision, RevisionRequest, RuntimeProblem } from "../index.ts";
import { countChanges, firstArtifacts, helper, compareText, me, readTweaks, repair, revise, sourceOf, writeTweaks, type Content, type Outcome, type Stored } from "./content.ts";
import { newId, wait } from "./shell.tsx";

/* 本地宿主：把产物、版本、修改和批注放在内存里。真正的应用在这里接自己的存储和助手。 */

export interface Message { id: string; from: "me" | "helper"; text: string; card?: { artifact: string; version?: string } }

const measured = (stored: Stored): Stored => ({
  ...stored,
  artifact: {
    ...stored.artifact,
    versions: stored.artifact.versions.map((version, at, all) => {
      const before = all[at - 1];
      return before ? { ...version, changes: countChanges(compareText(sourceOf(stored.contents[before.id]), sourceOf(stored.contents[version.id]))) } : version;
    }),
  },
});

const opening: readonly Message[] = [
  { id: "m1", from: "me", text: "做一个周末徒步的计划页，路线从龙井村到梅家坞。" },
  { id: "m2", from: "helper", text: "做好了。五站都列在上面，走到一站就打个勾。", card: { artifact: "hike", version: "hike-1" } },
  { id: "m3", from: "me", text: "加上里程和进度，再告诉我还剩多少路。另外写一份发给大家的说明，画一张海拔图。" },
  { id: "m4", from: "helper", text: "都放在这里了。计划页的按钮是刚加的，还没有试过。", card: { artifact: "hike", version: "hike-3" } },
  { id: "m5", from: "helper", text: "说明按第一次走山路的人来写。", card: { artifact: "guide" } },
  { id: "m6", from: "helper", text: "海拔图标出了最高点。", card: { artifact: "profile" } },
];

const firstNotes: Readonly<Record<string, readonly Annotation[]>> = {
  hike: [
    {
      id: "note-1", by: { name: "周然", kind: "person" }, at: Date.now() - 5_400_000, status: "open", text: "这里能不能写清楚在哪个站牌下集合？",
      target: { id: "note-1-target", kind: "element", label: "段落", locator: "body > main:nth-of-type(1) > p:nth-of-type(1)" },
      replies: [{ id: "reply-1", by: me, at: Date.now() - 3_600_000, text: "好，等确认了公交站再补。" }],
    },
  ],
};

export function useLocalHost(log: (name: string, detail?: string) => void) {
  const [store, setStore] = useState<Readonly<Record<string, Stored>>>(() => Object.fromEntries(Object.entries(firstArtifacts).map(([id, stored]) => [id, measured(stored)])));
  const [messages, setMessages] = useState(opening);
  const [currentId, setCurrentId] = useState("hike");
  const [versionId, setVersionId] = useState<string | null>(null);
  const [status, setStatus] = useState<ArtifactStatus>("ready");
  const [written, setWritten] = useState(0);
  const [revisions, setRevisions] = useState<Readonly<Record<string, readonly Revision[]>>>({});
  const [notes, setNotes] = useState(firstNotes);
  const [problems, setProblems] = useState<readonly RuntimeProblem[]>([]);

  const stored = store[currentId] ?? Object.values(store)[0];
  if (!stored) throw new Error("示例里至少要有一个产物");
  const { artifact, contents } = stored;
  const latest = artifact.versions.at(-1);
  const version = artifact.versions.find((item) => item.id === versionId) ?? latest;
  const content = contents[version?.id ?? ""];
  const list = useMemo(() => revisions[currentId] ?? [], [revisions, currentId]);
  const working = list.find((revision) => revision.status === "working");

  const patch = (id: string, change: (old: Stored) => Stored) => setStore((all) => { const old = all[id]; return old ? { ...all, [id]: change(old) } : all; });
  const patchRevision = (artifactId: string, id: string, change: Partial<Revision>) =>
    setRevisions((all) => ({ ...all, [artifactId]: (all[artifactId] ?? []).map((item) => (item.id === id ? { ...item, ...change } : item)) }));
  const setNotesHere = (change: (old: readonly Annotation[]) => readonly Annotation[]) => setNotes((all) => ({ ...all, [currentId]: change(all[currentId] ?? []) }));

  /** 存成新的一版，并返回它的 id。 */
  const addVersion = (artifactId: string, next: Content, extra: Partial<ArtifactVersion>): string => {
    const id = newId(artifactId);
    patch(artifactId, (old) => {
      const last = old.artifact.versions.at(-1);
      const added: ArtifactVersion = {
        id, number: (last?.number ?? 0) + 1, at: Date.now(), by: helper,
        changes: countChanges(compareText(sourceOf(old.contents[last?.id ?? ""]), sourceOf(next))), ...extra,
      };
      return { ...old, artifact: { ...old.artifact, updatedAt: Date.now(), versions: [...old.artifact.versions, added] }, contents: { ...old.contents, [id]: next } };
    });
    if (artifactId === currentId) { setVersionId(null); setProblems([]); }
    return id;
  };

  const say = (message: Omit<Message, "id">) => setMessages((old) => [...old, { ...message, id: newId("m") }]);

  /* 排队的修改一条一条来。每条做完，才轮到下一条。 */
  const waiting = working ? undefined : list.find((revision) => revision.status === "queued");
  useEffect(() => { if (waiting) patchRevision(currentId, waiting.id, { status: "working" }); }, [waiting, currentId]);
  useEffect(() => {
    if (!working) return;
    const timer = setTimeout(() => {
      const base = contents[latest?.id ?? ""] ?? {};
      try {
        const made: Outcome = working.action === "repair" ? repair(base) : revise(base, working);
        const id = addVersion(currentId, made.content, { summary: made.summary, request: working.text });
        patchRevision(currentId, working.id, { status: "done", reply: made.reply, versionId: id });
        say({ from: "helper", text: made.reply, card: { artifact: currentId, version: id } });
        setNotesHere((old) => old.map((note) => (note.status === "sent" ? { ...note, status: "resolved" } : note)));
      } catch (problem) {
        patchRevision(currentId, working.id, { status: "failed", error: problem instanceof Error ? problem.message : String(problem) });
        setNotesHere((old) => old.map((note) => (note.status === "sent" ? { ...note, status: "open" } : note)));
      }
    }, 1500);
    return () => clearTimeout(timer);
    // 只跟着这一条走；中途内容不会变，因为修改是一条条做的。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [working?.id, working?.status]);

  /* 假装在写：按行往外吐源代码。 */
  const lines = useMemo(() => sourceOf(contents[latest?.id ?? ""]).split("\n"), [contents, latest?.id]);
  useEffect(() => {
    if (status !== "generating") return;
    const step = Math.max(1, Math.round(lines.length / 40));
    const timer = setInterval(() => setWritten((old) => Math.min(lines.length, old + step)), 110);
    return () => clearInterval(timer);
  }, [status, lines.length]);
  useEffect(() => { if (status === "generating" && written >= lines.length) setStatus("ready"); }, [status, written, lines.length]);

  const ask = (request: RevisionRequest) => {
    log("onSubmit", `${request.text}${request.targets.length ? `（${request.targets.map((target) => target.label).join("、")}）` : ""}`);
    say({ from: "me", text: request.text });
    setRevisions((all) => ({ ...all, [currentId]: [...(all[currentId] ?? []), { ...request, id: newId("rev"), status: "queued", at: Date.now() }] }));
  };

  return {
    store, stored, artifact: { ...artifact, status }, content, version, latest, versionId, messages, status, problems, revisions: list, working,
    notes: notes[currentId] ?? [],
    progress: { value: written / Math.max(1, lines.length), label: "正在写页面", description: `${written} 行` },
    live: lines.slice(0, written).join("\n"),
    tweaks: readTweaks(content?.html, stored.controls),
    ask,
    open(id: string, version?: string) {
      setCurrentId(id);
      const all = store[id]?.artifact.versions ?? [];
      setVersionId(version && version !== all.at(-1)?.id ? version : null);
      setProblems([]);
      setStatus("ready");
    },
    show(id: string | null) { setVersionId(id); setProblems([]); log("onVersionChange", id ?? "null，跟着最新的走"); },
    setSituation(next: ArtifactStatus) { if (next === "generating") setWritten(0); else if (next === "stopped") setWritten(Math.round(lines.length * 0.55)); setStatus(next); },
    resume() { log("onResume"); setStatus("generating"); },
    regenerate() { log("onRetry"); setWritten(0); setStatus("generating"); },
    stop() { log("onStop"); setStatus("stopped"); },
    async rename(title: string) {
      log("onRename", title);
      await wait(350);
      if (Object.values(store).some((other) => other.artifact.id !== currentId && other.artifact.title === title)) throw new Error("已经有一个同名的产物了");
      patch(currentId, (old) => ({ ...old, artifact: { ...old.artifact, title } }));
    },
    async restore(from: ArtifactVersion) {
      log("onRestore", from.summary);
      await wait(450);
      addVersion(currentId, contents[from.id] ?? {}, { summary: from.summary ?? "", by: me, restoredFrom: from.id });
    },
    async nameVersion(target: ArtifactVersion, name: string) {
      log("onNameVersion", name || "去掉名字");
      await wait(250);
      patch(currentId, (old) => ({
        ...old,
        artifact: { ...old.artifact, versions: old.artifact.versions.map((item) => { if (item.id !== target.id) return item; const { name: _, ...rest } = item; return name ? { ...rest, name } : rest; }) },
      }));
    },
    async saveSource(next: Content) {
      log("onSave", "源代码");
      await wait(400);
      addVersion(currentId, next, { summary: "直接改了源代码", by: me });
    },
    async saveTweaks(values: ControlValues) {
      log("onSave", JSON.stringify(values));
      await wait(400);
      addVersion(currentId, { html: writeTweaks(content?.html ?? "", values) }, { summary: "调了外观", by: me });
    },
    /** 撤回一次修改：回到它之前的那一版。 */
    async undo(revision: Revision) {
      log("onUndo", revision.text);
      await wait(350);
      const at = artifact.versions.findIndex((item) => item.id === revision.versionId);
      const before = artifact.versions[at - 1];
      if (!before) throw new Error("前面已经没有版本了");
      addVersion(currentId, contents[before.id] ?? {}, { summary: `撤回“${revision.text}”`, by: me, restoredFrom: before.id });
    },
    cancel(revision: Revision) { log("onCancel", revision.text); patchRevision(currentId, revision.id, { status: "cancelled" }); },
    retry(revision: Revision) { log("onRetry", revision.text); patchRevision(currentId, revision.id, { status: "queued" }); },
    problem(next: Omit<RuntimeProblem, "id">) {
      setProblems((old) => {
        const same = old.find((item) => item.message === next.message);
        return same ? old.map((item) => (item === same ? { ...item, count: (item.count ?? 1) + 1 } : item)) : [...old, { ...next, id: newId("problem") }];
      });
    },
    clearProblems() { log("onClear"); setProblems([]); },
    async fix(list: readonly RuntimeProblem[], note: string) {
      log("onRepair", `${list.length} 个报错${note ? `，${note}` : ""}`);
      await wait(200);
      ask({ text: note || "修好这个报错", targets: [], action: "repair" });
    },
    async annotate(target: ContentTarget, text: string) {
      log("onSubmitDraft", text);
      await wait(200);
      const id = newId("note");
      setNotesHere((old) => [...old, { id, target, text, by: me, at: Date.now(), status: "open" }]);
      return id;
    },
    async reply(note: Annotation, text: string) {
      log("onReply", text);
      await wait(250);
      setNotesHere((old) => old.map((item) => (item.id === note.id ? { ...item, replies: [...(item.replies ?? []), { id: newId("reply"), by: me, at: Date.now(), text }] } : item)));
    },
    resolve(note: Annotation, resolved: boolean) {
      log("onResolve", resolved ? "解决" : "重新打开");
      setNotesHere((old) => old.map((item) => (item.id === note.id ? { ...item, status: resolved ? "resolved" : "open" } : item)));
    },
    removeNote(note: Annotation) { log("onDelete", note.text); setNotesHere((old) => old.filter((item) => item.id !== note.id)); },
    sendNotes(chosen: readonly Annotation[]) {
      log("onSend", `${chosen.length} 条批注`);
      const ids = new Set(chosen.map((note) => note.id));
      setNotesHere((old) => old.map((item) => (ids.has(item.id) ? { ...item, status: "sent" } : item)));
      ask({ text: chosen.map((note) => note.text).join("；"), targets: chosen.map((note) => note.target) });
    },
  };
}
export type LocalHost = ReturnType<typeof useLocalHost>;
