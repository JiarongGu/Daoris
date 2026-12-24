import { useMemo, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { CodeView, type CodeDiagnostic, type LineBlame } from "../code/CodeView.tsx";
import { formatRanges, type LineRange } from "../core/ranges.ts";
import type { LineAction } from "../parts/picked.tsx";
import { placeText } from "../parts/links.tsx";
import { files, longFile, wideFile } from "./samples.ts";
import { later, Stage, Toggle, useReport, useSize } from "./kit.tsx";

const scenes = [
  ["plain", "平常"], ["long", "两万多行"], ["partial", "只载入一段"], ["wide", "超长的行"], ["excerpt", "从中间开始"],
  ["loading", "载入中"], ["failed", "读不出来"], ["empty", "空文件"],
] as const;
type Scene = (typeof scenes)[number][0];

const PAGE = 400;
const day = "10 月 12 日";
const commits: LineBlame[] = [
  { id: "a41f0c2", author: "林晚", when: "8 月 3 日", summary: "记住读到哪里" },
  { id: "77ab901", author: "小满", when: day, summary: "写失败时放回队列并重试", agent: true },
  { id: "c90be31", author: "陈屿", when: "9 月 20 日", summary: "进度改用整数百分比" },
];

const notes: Record<Scene, string> = {
  plain: "点行号选一行，拖动或按住 Shift 选一段；右键或按 Shift+F10 看这几行能做什么。Ctrl+F 查找，Ctrl+G 去某一行。",
  long: "只画看得见的行，折叠、查找与缩略标记照样覆盖全文。",
  partial: "文件太大时先给开头，滚到底再接着读。",
  wide: "一行太长时先画前面一截，点「还有…」再看全。",
  excerpt: "行号从 1200 起，用来引用文件里的一段。",
  loading: "占位的灰条和真的代码差不多疏密。",
  failed: "说清为什么，并给一条出路。点「重试」会真的再读一次。",
  empty: "空文件也要说一声，免得以为没载入完。",
};

export function Reading() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<Scene>("plain");
  const [at, setAt] = useState(0);
  const [blame, setBlame] = useState(false);
  const [problems, setProblems] = useState(true);
  const [note, setNote] = useState(true);
  const [loaded, setLoaded] = useState(PAGE);
  const [more, setMore] = useState(false);
  const long = useMemo(() => scene === "long" || scene === "partial" ? longFile(2000) : "", [scene]);
  const lines = useMemo(() => long.split("\n"), [long]);
  const file = files[at];
  const main = scene === "plain" && at === 0;

  const spots = useMemo(() => {
    const all = files[0].value.split("\n");
    const find = (piece: string) => all.findIndex((line) => line.includes(piece));
    const flush = find("private async flush");
    const idle = find("private failures");
    const delay = find("const delay = RETRY");
    const mark = (line: number, piece: string) => ({ line: line + 1, column: all[line].indexOf(piece) + 1, endColumn: all[line].indexOf(piece) + piece.length + 1 });
    const diagnostics: CodeDiagnostic[] = [
      { ...mark(idle, "failures"), severity: "info", message: "只在 flush 里用到，可以收进重试的那个类里。", source: "review" },
      { ...mark(delay, "this.failures++"), severity: "warning", message: "表达式里带着改动，读的人容易漏看。", source: "eslint", code: "no-plusplus" },
      { ...mark(find("document.addEventListener"), "document"), severity: "error", message: "找不到名称 \"document\"。是否需要更改目标库？", source: "ts", code: "2584" },
    ];
    return { flush, retry: find("RETRY_DELAYS ="), end: find("export function percent"), diagnostics };
  }, []);
  const blameOf = useMemo(() => (line: number): LineBlame => {
    if (line > spots.end) return commits[2];
    return line > spots.flush || line === spots.retry + 1 ? commits[1] : commits[0];
  }, [spots]);

  const actions: LineAction[] = [
    { id: "quote", label: "放进对话", icon: "quote", shortcut: "q", onSelect: (lines, text) => report(`放进对话：${placeText({ path: file.path, line: lines[0]?.start })}，${text.length} 个字符`) },
    { id: "assign", label: "交给成员修改", icon: "agent", onSelect: (lines) => report(`交给成员：第 ${formatRanges(lines)} 行`) },
  ];

  const retry = async () => {
    setScene("loading");
    await later(900);
    setScene("plain");
    report("重新读到了文件");
  };
  const loadMore = async () => {
    setMore(true);
    await later(600);
    setLoaded((before) => Math.min(lines.length, before + PAGE));
    setMore(false);
  };

  const shared = { size, onSelectionChange: (lines: readonly LineRange[]) => report(lines.length ? `选中第 ${formatRanges(lines)} 行` : "取消选择") };
  const view = () => {
    switch (scene) {
      case "long": return <CodeView key={scene} {...shared} value={long} path="src/shared/words.generated.ts" />;
      case "partial": return (
        <CodeView
          key={scene} {...shared} value={lines.slice(0, loaded).join("\n")} path="src/shared/words.generated.ts"
          partial={{ total: lines.length, busy: more, onMore: () => void loadMore() }}
        />
      );
      case "wide": return <CodeView key={scene} {...shared} value={wideFile()} path="public/app.min.js" />;
      case "excerpt": return (
        <CodeView
          key={scene} {...shared} value={longFile(6)} firstLine={1200} path="src/shared/words.generated.ts"
          highlights={[{ start: 1204, end: 1208 }, { start: 1215, end: 1215, tone: "added" }, { start: 1217, end: 1218, tone: "changed" }]}
          notice="只引用了其中一段，前后还有代码"
        />
      );
      case "loading": return <CodeView key={scene} size={size} value="" path={file.path} status="loading" />;
      case "failed": return <CodeView key={scene} size={size} value="" path={file.path} status="failed" problem="文件在另一个程序里被锁住了" onRetry={() => void retry()} />;
      case "empty": return <CodeView key={scene} size={size} value="" path="src/reader/todo.ts" />;
      default: return (
        <CodeView
          key={file.path} {...shared} value={file.value} path={file.path} actions={actions}
          diagnostics={main && problems ? spots.diagnostics : undefined}
          blame={blame && main ? blameOf : undefined} onOpenBlame={(entry) => report(`打开提交 ${entry.id}：${entry.summary}`)}
          notes={main && note ? [{
            id: "why", line: spots.retry + 1,
            content: (
              <div className="du-developer-demo-remark">
                <span><b>小满</b>：三次之后一直是 20 秒一次，不会越等越久。</span>
                <Button size="xs" variant="ghost" onClick={() => { setNote(false); report("收起了附注"); }}>知道了</Button>
              </div>
            ),
          }] : undefined}
        />
      );
    }
  };

  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene} note={notes[scene]}
      tools={main && <><Toggle on={problems} onChange={setProblems}>问题</Toggle><Toggle on={blame} onChange={setBlame}>来历</Toggle><Toggle on={note} onChange={setNote}>附注</Toggle></>}
    >
      {scene === "plain" ? (
        <div className="du-developer-demo-shelf">
          <nav aria-label="示例文件">
            {files.map((item, index) => <button key={item.path} type="button" aria-current={index === at || undefined} title={item.path} onClick={() => setAt(index)}>{item.path.split("/").at(-1)}</button>)}
          </nav>
          {view()}
        </div>
      ) : view()}
    </Stage>
  );
}
