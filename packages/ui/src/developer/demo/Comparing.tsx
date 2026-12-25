import { Area } from "../../foundation/input.tsx";
import { useMemo, useState } from "react";
import { applyDecisions, diffText, type FileChange } from "../core/diff.ts";
import type { DiffMode } from "../core/rows.ts";
import { CodeBlock } from "../code/CodeBlock.tsx";
import { DiffFile, splitChange } from "../diff/DiffFile.tsx";
import type { Decisions } from "../diff/DiffView.tsx";
import { hugeChange, progressChange, special, syncChange } from "./changes.ts";
import { later, Stage, Toggle, useReport, useSize } from "./kit.tsx";

const scenes = [
  ["keep", "挑着采用"], ["own", "自己改改看"], ["patch", "只有补丁"], ["created", "新文件"], ["deleted", "删掉的"], ["moved", "只改了位置"],
  ["mode", "只改了权限"], ["binary", "不是文字"], ["huge", "改动很大"], ["loading", "载入中"], ["failed", "比较失败"],
] as const;
type Scene = (typeof scenes)[number][0];

const left = `function greet(name) {
  const hour = new Date().getHours();
  if (hour < 12) {
    return "早上好，" + name;
  }
  return "你好，" + name;
}
`;
const right = `function greet(name, now = new Date()) {
  const hour = now.getHours();
  if (hour < 6) {
    return \`夜深了，\${name}\`;
  }
  if (hour < 12) {
    return \`早上好，\${name}\`;
  }
  return \`你好，\${name}\`;
}
`;

const notes: Partial<Record<Scene, string>> = {
  keep: "大块已拆成小处。按 A 采用、X 退回，再按一次撤回；下面是照你的取舍拼出的文件。",
  own: "改两边任何一个字，对照立刻重算。",
  patch: "补丁里没带的行，点「载入」之后就能展开。",
  huge: "几千行的改动先不画，点一下再看；画出来也照样顺滑。",
};

export function Comparing() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<Scene>("keep");
  const [mode, setMode] = useState<DiffMode>("split");
  const [wrap, setWrap] = useState(false);
  const [decisions, setDecisions] = useState<Decisions>({});
  const [before, setBefore] = useState(left);
  const [after, setAfter] = useState(right);
  const [loose, setLoose] = useState(false);
  const [full, setFull] = useState(false);
  const [viewed, setViewed] = useState(false);
  const pieces = useMemo(() => splitChange(progressChange), []);
  const own = useMemo(() => diffText(before, after, { path: "greet.js", ignoreWhitespace: loose }), [before, after, loose]);
  const huge = useMemo(() => scene === "huge" ? hugeChange() : null, [scene]);
  const result = useMemo(() => applyDecisions(pieces, decisions, "rejected").join("\n"), [pieces, decisions]);
  const taken = pieces.hunks.filter((hunk) => decisions[hunk.id] === "accepted").length;

  const shared = { size, mode, wrap, onModeChange: setMode, onOpenFile: () => report("在编辑器里打开") };
  const plain: Partial<Record<Scene, FileChange>> = { created: special.created, deleted: special.deleted, moved: special.moved, mode: special.mode, binary: special.binary };
  const view = () => {
    if (scene === "keep") return (
      <div className="du-developer-demo-split">
        <DiffFile
          {...shared} file={pieces} decisions={decisions} viewed={viewed} onViewedChange={setViewed}
          onDecide={(hunk, decision) => setDecisions((now) => ({ ...now, [hunk.id]: decision ?? undefined }))}
        />
        <CodeBlock title={`照你的取舍 · 采用了 ${taken} / ${pieces.hunks.length} 处`} value={result} language="ts" size={size} collapseAfter={Infinity} />
      </div>
    );
    if (scene === "own") return (
      <div className="du-developer-demo-split">
        <div className="du-developer-demo-pair" data-code="">
          <label>原来<Area mono size="sm" spellCheck={false} minRows={8} value={before} onChange={setBefore} /></label>
          <label>现在<Area mono size="sm" spellCheck={false} minRows={8} value={after} onChange={setAfter} /></label>
        </div>
        <DiffFile {...shared} file={own} />
      </div>
    );
    if (scene === "patch") return <DiffFile key={scene} {...shared} file={full ? syncChange : special.patch} onRequestContext={async () => { await later(700); setFull(true); }} />;
    if (scene === "loading") return <DiffFile key={scene} {...shared} file={syncChange} status="loading" />;
    if (scene === "failed") return <DiffFile key={scene} {...shared} file={syncChange} status="failed" problem="原来的那个版本已经被清理了" onRetry={() => { setScene("loading"); void later(900).then(() => setScene("patch")); }} />;
    const file = huge ?? plain[scene];
    return file && <DiffFile key={scene} {...shared} file={file} />;
  };
  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene} note={notes[scene]}
      tools={<><Toggle on={wrap} onChange={setWrap}>自动换行</Toggle>{scene === "own" && <Toggle on={loose} onChange={setLoose}>不计空白</Toggle>}</>}
    >
      {view()}
    </Stage>
  );
}
