import { useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { CodeView, type CodeViewHandle } from "../code/CodeView.tsx";
import { ProblemList, type Problem } from "../code/ProblemList.tsx";
import { StackTrace } from "../code/StackTrace.tsx";
import type { FilePlace } from "../core/paths.ts";
import { placeText } from "../parts/Links.tsx";
import { files, stacks } from "./samples.ts";
import { later, Stage, useReport, useSize } from "./Kit.tsx";

const scenes = [["list", "问题列表"], ["clean", "没有问题"], ["stack", "调用栈"]] as const;
const kinds = Object.keys(stacks) as (keyof typeof stacks)[];

function collect(): Problem[] {
  const at = (path: string, piece: string, rest: Omit<Problem, "path" | "line" | "column" | "endColumn">, mark = piece): Problem => {
    const lines = files.find((file) => file.path === path)!.value.split("\n");
    const line = Math.max(0, lines.findIndex((text) => text.includes(piece)));
    const column = lines[line].indexOf(mark) + 1;
    return { ...rest, path, line: line + 1, column, endColumn: column + mark.length };
  };
  return [
    at("src/shelf/BookCard.tsx", "percent(progress, chapters) : 0", { severity: "error", message: "类型“Progress | null”的参数不能赋给类型“Progress”的参数。", source: "ts", code: "2345" }, "progress"),
    at("src/shelf/BookCard.tsx", "<img src={cover}", { severity: "warning", message: "图片应写明宽高，免得载入后页面跳动。", source: "eslint", code: "img-size" }, "<img"),
    at("src/reader/progress.ts", "const delay = RETRY", { severity: "warning", message: "表达式里带着改动，读的人容易漏看。", source: "eslint", code: "no-plusplus" }, "this.failures++"),
    at("src/reader/progress.ts", "return `已读", { severity: "info", message: "这句话还没有放进词表。", source: "words" }, "已读"),
    at("server/sync.py", "async def push(client", { severity: "error", message: "参数“client”缺少类型标注", source: "mypy", code: "no-untyped-def" }, "client"),
    at("server/sync.py", "raise RuntimeError", { severity: "info", message: "可以换成自己的异常类，调用的人好分辨。", source: "ruff", code: "TRY003" }, "RuntimeError"),
  ];
}

export function Problems() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<(typeof scenes)[number][0]>("list");
  const [problems, setProblems] = useState<readonly Problem[]>(collect);
  const [busy, setBusy] = useState(false);
  const [path, setPath] = useState("src/shelf/BookCard.tsx");
  const [kind, setKind] = useState(kinds[0]);
  const code = useRef<CodeViewHandle>(null);
  const file = files.find((item) => item.path === path)!;
  const here = useMemo(() => problems.filter((problem) => problem.path === path), [problems, path]);

  const go = (place: FilePlace) => {
    const target = files.find((item) => place.path.endsWith(item.path));
    report(target ? `去 ${placeText({ ...place, path: target.path })}` : `示例里没有 ${place.path}`);
    if (!target) return;
    setPath(target.path);
    // 换了文件要等它画好才滚得到。
    requestAnimationFrame(() => requestAnimationFrame(() => code.current?.reveal(place.line ?? 1)));
  };
  const check = async () => {
    setBusy(true);
    await later(1400);
    setProblems(collect());
    setBusy(false);
    report("又检查了一遍");
  };

  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene} note={scene === "list" ? "点一条就去到那一行。重新检查时，旧的结果留着能看。" : undefined}
      tools={scene === "list" ? <Button size="xs" variant="ghost" icon="refresh" busy={busy} onClick={() => void check()}>重新检查</Button>
        : scene === "stack" && kinds.map((item) => <Button key={item} size="xs" variant={item === kind ? "soft" : "ghost"} aria-pressed={item === kind} onClick={() => setKind(item)}>{item}</Button>)}
    >
      {scene === "clean" ? <ProblemList problems={[]} /> : (
        <div className="du-developer-demo-split" data-side="">
          {scene === "list" ? (
            <ProblemList
              problems={problems} busy={busy} onOpen={go}
              renderActions={(problem) => (
                <Button size="xs" variant="ghost" onClick={() => { setProblems((before) => before.filter((item) => item !== problem)); report(`交给成员：${problem.message}`); }}>交给成员</Button>
              )}
            />
          ) : <div className="du-developer-demo-scroll"><StackTrace key={kind} value={stacks[kind]} onOpen={go} /></div>}
          <CodeView key={path} ref={code} value={file.value} path={file.path} size={size} diagnostics={here} />
        </div>
      )}
    </Stage>
  );
}
