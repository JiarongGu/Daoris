import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "../foundation/button.tsx";
import {
  addNodes, Canvas, CanvasFinder, CanvasHelp, CanvasPanel, CanvasPresence, CanvasToolbar, emptyDocument, MindMap, MindMapBar, MiniMap,
  SelectionBar, standardKinds, topicToOutline, updateNodeData, useCanvasHistory, useHistory, viewTools, withId, ZoomControls,
  type CanvasDocument, type CanvasEdge, type CanvasHandle, type CanvasNode, type CanvasNodeKinds, type CanvasNodeProps, type CanvasPeer,
  type CanvasTone, type MindDirection, type MindTopic, type NewCanvasNode, type Point,
} from "./index.ts";
import "./demo.css";

// ---- sample content ----

const meadow = `data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 150"><rect width="240" height="150" fill="#dfe9ee"/><circle cx="186" cy="40" r="17" fill="#f3c98b"/>'
  + '<path d="M0 98C48 66 92 72 128 94s78 18 112-6v62H0Z" fill="#a9bd8c"/><path d="M0 122c62-26 118-16 240-4v32H0Z" fill="#7f9a68"/></svg>',
)}`;

const node = (id: string, type: string, x: number, y: number, data: object, more: Partial<CanvasNode> = {}): CanvasNode => ({ id, type, x, y, data, ...more });
const edge = (id: string, source: string, target: string, more: Partial<CanvasEdge> = {}): CanvasEdge => ({ id, source, target, ...more });

const picnic: CanvasDocument = {
  nodes: [
    node("before", "frame", 0, 70, { title: "出发前", tone: "sand" }, { width: 560, height: 330 }),
    node("day", "frame", 640, 70, { title: "当天", tone: "sage" }, { width: 560, height: 330 }),
    node("title", "text", 0, 0, { text: "周六去湖边野餐", size: "heading" }),
    node("place", "card", 28, 120, { title: "定地点", description: "东岸草坪，离停车场近，有树荫。", icon: "flag", tone: "sand", state: "done", stateText: "已定" }, { width: 230, parent: "before" }),
    node("food", "card", 304, 120, { title: "分头带吃的", description: "主食、水果、喝的各一份。", icon: "checklist", tone: "sand", state: "busy", meta: "还差喝的" }, { width: 230, parent: "before" }),
    node("rain", "note", 28, 272, { text: "下雨就改去美术馆，票不用提前买。", tone: "sand", author: "小禾" }, { width: 230, parent: "before" }),
    node("meet", "card", 668, 120, { title: "十点门口碰头", icon: "clock", tone: "sage", meta: "地铁 2 号口" }, { width: 220, parent: "day" }),
    node("kite", "card", 944, 120, { title: "放风筝", description: "风大就先吃。", icon: "star", tone: "sage", state: "waiting" }, { width: 220, parent: "day" }),
    node("photo", "image", 944, 246, { src: meadow, alt: "湖边草坪，远处有树和太阳", caption: "上次拍的草坪" }, { width: 220, height: 134, parent: "day" }),
    node("ask", "shape", 690, 264, { shape: "diamond", text: "风大吗？", tone: "sky" }, { width: 176, height: 104, parent: "day" }),
  ],
  edges: [
    edge("e1", "place", "food"),
    edge("e2", "food", "meet", { label: "东西备齐" }),
    edge("e3", "meet", "ask", { shape: "step" }),
    edge("e4", "ask", "kite", { shape: "step", label: "不大" }),
    edge("e5", "place", "rain", { dashed: true, arrow: "none" }),
  ],
};

interface PersonData {
  name: string;
  role: string;
  tone: CanvasTone;
}

function PersonNode({ node: { data } }: CanvasNodeProps<PersonData>) {
  return (
    <div className="du-canvas-demo-person" data-tone={data.tone}>
      <b aria-hidden="true">{data.name.slice(-1)}</b>
      <span>{data.name}<small>{data.role}</small></span>
    </div>
  );
}

const personKinds: CanvasNodeKinds = {
  ...standardKinds,
  person: { component: PersonNode, label: "人物", resize: "none", tones: true, defaultSize: { width: 150, height: 54 } },
};

const person = (id: string, name: string, role: string, tone: CanvasTone, x: number, y: number): CanvasNode =>
  node(id, "person", x, y, { name, role, tone }, { label: name });

const family: CanvasDocument = {
  nodes: [
    person("mu", "贾母", "荣国府老太太", "accent", 0, 180), person("she", "贾赦", "长子", "sand", 270, 60), person("zheng", "贾政", "次子", "sand", 270, 180),
    person("min", "贾敏", "女儿", "sand", 270, 300), person("lian", "贾琏", "贾赦之子", "sage", 560, 0), person("bao", "贾宝玉", "贾政之子", "sage", 560, 150),
    person("tan", "贾探春", "贾政之女", "sage", 560, 230), person("dai", "林黛玉", "贾敏之女", "plum", 560, 330), person("feng", "王熙凤", "管家", "sky", 850, 0),
  ],
  edges: [
    edge("f1", "mu", "she"), edge("f2", "mu", "zheng"), edge("f3", "mu", "min"), edge("f4", "she", "lian"), edge("f5", "zheng", "bao"),
    edge("f6", "zheng", "tan"), edge("f7", "min", "dai"), edge("f8", "lian", "feng", { label: "夫妻", arrow: "none" }),
    edge("f9", "bao", "dai", { label: "姑表", arrow: "both", dashed: true, tone: "plum", sourcePort: "right", targetPort: "right" }),
  ],
};

const topic = (id: string, text: string, children: readonly MindTopic[] = [], more: Partial<MindTopic> = {}): MindTopic => ({ id, text, children, ...more });

const moving: MindTopic = topic("root", "搬家", [
  topic("m1", "旧家", [topic("m11", "退租", [topic("m111", "约验房"), topic("m112", "拿回押金")]), topic("m12", "送走不用的")]),
  topic("m2", "打包", [topic("m21", "先装不常用的"), topic("m22", "每箱写清去哪间", [], { note: "字朝外" }), topic("m23", "随身带的一袋", [topic("m231", "证件"), topic("m232", "充电器")])]),
  topic("m3", "新家", [topic("m31", "量门宽"), topic("m32", "开通水电网"), topic("m33", "先铺床")]),
  topic("m4", "告诉别人", [topic("m41", "快递地址"), topic("m42", "银行和单位")], { collapsed: true }),
]);

const crowd = (count: number): CanvasDocument => {
  const wide = Math.ceil(Math.sqrt(count));
  const tones: readonly CanvasTone[] = ["neutral", "sand", "sage", "sky", "plum"];
  const nodes = Array.from({ length: count }, (_, at) => node(
    `c${at}`, "card", (at % wide) * 250, Math.floor(at / wide) * 130, { title: `第 ${at + 1} 张`, tone: tones[at % 5], meta: `第 ${Math.floor(at / wide) + 1} 排` }, { width: 190 },
  ));
  const edges = nodes.flatMap((_, at) => at % 3 === 0 && at + 1 < count && (at + 1) % wide !== 0 ? [edge(`l${at}`, `c${at}`, `c${at + 1}`)] : []);
  return { nodes, edges };
};

// ---- the frame around every scene ----

type Width = "wide" | "middle" | "narrow";

function Choice<T extends string>({ label, value, options, onChange }: {
  label: string; value: T; options: readonly (readonly [T, string])[]; onChange: (value: T) => void;
}) {
  return (
    <div role="group" aria-label={label} className="du-canvas-demo-choice">
      {options.map(([key, words]) => <button key={key} type="button" aria-pressed={value === key} onClick={() => onChange(key)}>{words}</button>)}
    </div>
  );
}

const Act = ({ onClick, children }: { onClick: () => void; children: ReactNode }) =>
  <Button size="sm" onClick={onClick}>{children}</Button>;

function useLog() {
  const [lines, setLines] = useState<readonly { id: number; words: string }[]>([]);
  const count = useRef(0);
  const log = (words: string) => {
    count.current += 1;
    const id = count.current;
    setLines((old) => [{ id, words }, ...old].slice(0, 4));
  };
  const view = <ul className="du-canvas-demo-log" aria-label="最近的事件">{lines.length === 0 ? <li>动一动画布，这里会写出收到的事件。</li> : lines.map((line) => <li key={line.id}>{line.words}</li>)}</ul>;
  return { log, view };
}

const Corner = () => (
  <CanvasPanel position="bottom-right"><MiniMap /><CanvasHelp /></CanvasPanel>
);

// ---- scenes ----

function FreeScene({ width }: { width: Width }) {
  const history = useCanvasHistory(picnic);
  const canvas = useRef<CanvasHandle>(null);
  const { log, view } = useLog();
  const [grid, setGrid] = useState<"dots" | "lines" | "none">("dots");
  const [snap, setSnap] = useState<"guides" | "grid">("guides");
  const [mode, setMode] = useState<"edit" | "read">("edit");
  const add = (made: NewCanvasNode, words: string) => {
    const created = withId(made);
    canvas.current?.commit((now) => addNodes(now, [created]), { kind: "create", label: words, ids: [created.id] });
    canvas.current?.select([created.id]);
  };
  const takeText = (data: DataTransfer, point: Point): boolean => {
    const files = [...data.files];
    const words = data.getData("text/plain").trim();
    files.forEach((file, at) => add(
      { type: "card", x: Math.round(point.x) + at * 24, y: Math.round(point.y) + at * 24, width: 220, data: { title: file.name, icon: "file", meta: `${Math.max(1, Math.round(file.size / 1024))} KB` } }, "放入文件",
    ));
    if (files.length === 0 && words) add({ type: "note", x: Math.round(point.x), y: Math.round(point.y), width: 200, data: { text: words, tone: "sky" } }, "放入文字");
    return files.length > 0 || words !== "";
  };
  return (
    <>
      <p className="du-canvas-demo-about">拖卡片时会对齐、等距吸附；从节点边上的圆点拉出连线，拉到空白处会新建一张卡片接上。双击空白写便签，也可以把文件或文字拖进来。</p>
      <div className="du-canvas-demo-bar">
        <Choice label="能否修改" value={mode} onChange={setMode} options={[["edit", "可编辑"], ["read", "只看"]]} />
        <Choice label="网格" value={grid} onChange={setGrid} options={[["dots", "点"], ["lines", "线"], ["none", "无"]]} />
        <Choice label="吸附" value={snap} onChange={setSnap} options={[["guides", "对齐参考线"], ["grid", "吸附网格"]]} />
        <Act onClick={() => history.reset(picnic)}>恢复示例</Act>
      </div>
      <div className="du-canvas-demo-stage" data-width={width}>
        <Canvas ref={canvas} label="野餐安排" document={history.value} history={history} readOnly={mode === "read"} grid={grid} snapToGrid={snap === "grid"} guides={snap === "guides"}
          onChange={(next, change) => { history.change(next, change); log(`${change.label}（${change.kind}）`); }}
          onConnectBlank={(_from, point) => ({ type: "card", x: Math.round(point.x), y: Math.round(point.y) - 22, width: 200, data: { title: "" } })}
          onBlankDoubleClick={(point) => add({ type: "note", x: Math.round(point.x) - 90, y: Math.round(point.y) - 40, width: 180, data: { text: "", tone: "sand" } }, "添加便签")}
          onDropData={takeText} onPasteData={takeText} onOpenNode={(opened) => log(`打开节点 ${opened.id}`)}
          onMenu={(request) => log(`右键${{ node: "节点", edge: "连线", blank: "空白" }[request.target]}，选中 ${request.selection.length} 项`)}
          empty={<div className="du-canvas-demo-empty"><strong>画布是空的</strong><span>选一样工具点一下，或双击写便签。</span></div>}>
          <CanvasPanel position="top-left"><ZoomControls /></CanvasPanel>
          <CanvasPanel position="top-right"><CanvasFinder /></CanvasPanel>
          <CanvasPanel position="bottom"><CanvasToolbar /></CanvasPanel>
          <Corner />
          <SelectionBar />
        </Canvas>
      </div>
      {view}
    </>
  );
}

function RelationScene({ width }: { width: Width }) {
  const history = useCanvasHistory(family);
  const canvas = useRef<CanvasHandle>(null);
  const arrange = (direction: "right" | "down") => {
    canvas.current?.arrange({ ids: history.value.nodes.map((item) => item.id), direction, layerGap: 110, nodeGap: 26 });
    requestAnimationFrame(() => canvas.current?.fit());
  };
  return (
    <>
      <p className="du-canvas-demo-about">节点的样子由你给。选中一个人按 C，可以全用键盘连到另一个人；按 E 轮流看与他有关的连线。选中连线后可以拖两端改接。</p>
      <div className="du-canvas-demo-bar"><Act onClick={() => arrange("right")}>横向整理</Act><Act onClick={() => arrange("down")}>纵向整理</Act><Act onClick={() => history.reset(family)}>恢复示例</Act></div>
      <div className="du-canvas-demo-stage" data-width={width}>
        <Canvas ref={canvas} label="红楼梦人物关系" document={history.value} onChange={history.change} history={history} kinds={personKinds} grid="none" defaultSelection={["bao"]}>
          <CanvasPanel position="top-left"><CanvasToolbar orientation="horizontal" size="compact" /></CanvasPanel>
          <CanvasPanel position="top-right"><CanvasFinder wordsOf={(id) => (history.value.nodes.find((item) => item.id === id)?.data as Partial<PersonData> | undefined)?.role ?? ""} /></CanvasPanel>
          <CanvasPanel position="bottom-left"><ZoomControls /></CanvasPanel>
          <Corner />
          <SelectionBar />
        </Canvas>
      </div>
    </>
  );
}

function MindScene({ width }: { width: Width }) {
  const history = useHistory<MindTopic>(moving);
  const [direction, setDirection] = useState<MindDirection>("both");
  const [mode, setMode] = useState<"edit" | "read">("edit");
  const [outline, setOutline] = useState(false);
  return (
    <>
      <p className="du-canvas-demo-about">选中主题后，Tab 加下级，回车加同级，空格改字，方向键走动，句点收起。拖到别的主题上换位置。复制出去是缩进大纲，粘贴一段大纲会变成主题。</p>
      <div className="du-canvas-demo-bar">
        <Choice label="布局" value={direction} onChange={setDirection} options={[["both", "两侧"], ["right", "向右"], ["left", "向左"], ["down", "向下"]]} />
        <Choice label="能否修改" value={mode} onChange={setMode} options={[["edit", "可编辑"], ["read", "只看"]]} />
        <Act onClick={() => setOutline((shown) => !shown)}>{outline ? "收起大纲" : "看大纲"}</Act>
        <Act onClick={() => history.reset(moving)}>恢复示例</Act>
      </div>
      <div className="du-canvas-demo-stage" data-width={width}>
        <MindMap label="搬家" root={history.value} onChange={history.change} history={history} direction={direction} readOnly={mode === "read"}>
          <CanvasPanel position="bottom-left"><CanvasToolbar size="compact" /><ZoomControls /></CanvasPanel>
          <CanvasPanel position="top-right"><CanvasFinder /></CanvasPanel>
          <CanvasPanel position="bottom-right"><MiniMap width={140} height={92} /></CanvasPanel>
          <MindMapBar />
        </MindMap>
      </div>
      {outline && <pre className="du-canvas-demo-outline">{topicToOutline(history.value)}</pre>}
    </>
  );
}

function TogetherScene({ width }: { width: Width }) {
  const [shared, setShared] = useState(picnic);
  const [clock, setClock] = useState(0);
  const [running, setRunning] = useState(true);
  const [mine, setMine] = useState<Point | null>(null);
  const turn = useRef(0);
  useEffect(() => {
    if (!running) return;
    const timer = setInterval(() => setClock((now) => now + 1), 120);
    return () => clearInterval(timer);
  }, [running]);
  const peers: readonly CanvasPeer[] = [
    { id: "he", name: "小禾", hue: 4, cursor: { x: 420 + Math.sin(clock / 14) * 120, y: 250 + Math.cos(clock / 11) * 50 }, selection: ["food"], doing: "在看清单" },
    { id: "helper", name: "助手", hue: 1, cursor: { x: 1010 + Math.cos(clock / 17) * 80, y: 220 + Math.sin(clock / 9) * 40 }, selection: ["kite"], doing: "在补说明" },
  ];
  const others = () => {
    turn.current += 1;
    const words = ["还差喝的", "喝的有了", "水果也有了"][turn.current % 3];
    setShared((now) => updateNodeData(now, ["food"], { meta: words }));
  };
  return (
    <>
      <p className="du-canvas-demo-about">两位同伴的指针由示例脚本带动，没有真的联网。按住“分头带吃的”拖动时让小禾改一处，两边的改动都会留下。</p>
      <div className="du-canvas-demo-bar">
        <Act onClick={others}>让小禾改一处</Act><Act onClick={() => setRunning((now) => !now)}>{running ? "让他们停下" : "让他们动起来"}</Act>
        <span className="du-canvas-demo-about">{mine ? `我的指针 ${Math.round(mine.x)}, ${Math.round(mine.y)}` : "我的指针不在画布上"}</span>
      </div>
      <div className="du-canvas-demo-stage" data-width={width}>
        <Canvas label="一起安排野餐" document={shared} onChange={setShared} onPointerWorld={setMine}>
          <CanvasPresence peers={peers} />
          <CanvasPanel position="bottom"><CanvasToolbar size="compact" /></CanvasPanel>
          <CanvasPanel position="bottom-left"><ZoomControls /></CanvasPanel>
          <SelectionBar />
        </Canvas>
      </div>
    </>
  );
}

type Edge = "empty" | "loading" | "error" | "unknown" | "crowd";

function EdgeScene({ width }: { width: Width }) {
  const [shown, setShown] = useState<Edge>("empty");
  const [tries, setTries] = useState(0);
  const blank = useCanvasHistory(emptyDocument);
  const many = useCanvasHistory(() => crowd(900));
  const odd: CanvasDocument = {
    nodes: [
      node("x", "hologram", 0, 0, {}), node("broken", "image", 320, -30, { src: "data:image/png;base64,AA==", alt: "坏掉的图片" }, { width: 220, height: 140 }),
      node("long", "card", 0, 130, { title: "一个特别特别长的标题会自己换行，不会把卡片撑破，也不会盖住旁边的东西", description: "说明最多三行。".repeat(16), state: "problem" }, { width: 260 }),
      node("fixed", "note", 320, 150, { text: "这张锁住了，拖不动，也删不掉。", tone: "plum" }, { width: 220, locked: true }),
    ],
    edges: [edge("xe", "x", "broken"), edge("gone", "x", "nobody")],
  };
  const history = shown === "crowd" ? many : blank;
  const retrying = shown === "error" && tries > 0;
  useEffect(() => {
    if (!retrying) return;
    const timer = setTimeout(() => setTries(0), 1200);
    return () => clearTimeout(timer);
  }, [retrying]);
  return (
    <>
      <p className="du-canvas-demo-about">空白、载入、没载入、认不出的内容和九百张卡片。没载入时重试会再失败一次，方便看两种状态怎么接。</p>
      <Choice label="状态" value={shown} onChange={(next) => { setShown(next); setTries(0); }}
        options={[["empty", "空白"], ["loading", "载入中"], ["error", "没载入"], ["unknown", "内容有问题"], ["crowd", "九百张"]]} />
      <div className="du-canvas-demo-stage" data-width={width}>
        <Canvas key={shown} label="状态示例" document={shown === "unknown" ? odd : history.value} onChange={shown === "unknown" ? undefined : history.change} history={history}
          tools={shown === "unknown" ? viewTools : undefined} status={shown === "loading" || retrying ? "loading" : shown === "error" ? "error" : "ready"}
          statusText={shown === "error" && !retrying ? "这张画布没有载入，网络好像断了" : undefined} onRetry={() => setTries((now) => now + 1)}
          empty={<div className="du-canvas-demo-empty"><strong>从这里开始</strong><span>选一样工具，在画布上点一下。</span></div>}>
          {(shown === "empty" || shown === "crowd" || shown === "unknown") && (
            <>
              <CanvasPanel position="bottom"><CanvasToolbar /></CanvasPanel>
              <CanvasPanel position="top-left"><ZoomControls /></CanvasPanel>
              <CanvasPanel position="top-right"><CanvasFinder /></CanvasPanel>
              {shown === "crowd" && <CanvasPanel position="bottom-right"><MiniMap /></CanvasPanel>}
              <SelectionBar />
            </>
          )}
        </Canvas>
      </div>
    </>
  );
}

const scenes = [
  { id: "free", name: "自由画布", Scene: FreeScene },
  { id: "relation", name: "关系图", Scene: RelationScene },
  { id: "mind", name: "思维导图", Scene: MindScene },
  { id: "together", name: "一起用", Scene: TogetherScene },
  { id: "edge", name: "状态与边界", Scene: EdgeScene },
] as const;

export default function Demo() {
  const [at, setAt] = useState(0);
  const [width, setWidth] = useState<Width>("wide");
  const { Scene } = scenes[at];
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const by = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
    if (!by) return;
    event.preventDefault();
    const next = (at + by + scenes.length) % scenes.length;
    setAt(next);
    event.currentTarget.querySelectorAll<HTMLElement>("[role=tab]")[next]?.focus();
  };
  return (
    <section className="du-canvas-demo" aria-label="画布示例">
      <div className="du-canvas-demo-bar">
        <div role="tablist" aria-label="示例" className="du-canvas-demo-choice" onKeyDown={onKeyDown}>
          {scenes.map((scene, index) => (
            <button key={scene.id} type="button" role="tab" id={`du-canvas-tab-${scene.id}`} aria-selected={index === at} aria-controls="du-canvas-scene"
              tabIndex={index === at ? 0 : -1} onClick={() => setAt(index)}>{scene.name}</button>
          ))}
        </div>
        <Choice label="画布宽度" value={width} onChange={setWidth} options={[["wide", "宽"], ["middle", "中"], ["narrow", "窄"]]} />
      </div>
      <div role="tabpanel" id="du-canvas-scene" aria-labelledby={`du-canvas-tab-${scenes[at].id}`} className="du-canvas-demo">
        <Scene key={scenes[at].id} width={width} />
      </div>
    </section>
  );
}
