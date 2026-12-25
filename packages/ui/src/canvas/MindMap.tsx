import { createContext, use, useEffect, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { cx, Icon, useReducedMotion, useStable } from "./base.ts";
import { Canvas, type CanvasProps } from "./Canvas.tsx";
import { useCanvas, type CanvasActions, type CanvasHandle } from "./context.ts";
import type { Direction } from "./geometry.ts";
import type { HistoryControls } from "./history.ts";
import { InlineText } from "./inline.tsx";
import {
  copyTopic, countTopics, findTopic, insertTopic, isWithin, layoutMind, moveTopic, newTopic, outlineToTopics, removeTopics, shiftTopic,
  topicToOutline, updateTopic, type MindDirection, type MindSide, type MindTopic,
} from "./mind.ts";
import { CanvasFloat, canvasTones, ToneButtons, useKeepFocus } from "./panels.tsx";
import { StripRule, ToolButton, ToolStrip } from "./strip.tsx";
import { canvasText, type CanvasText } from "./text.ts";
import { viewTools } from "./tools.tsx";
import type { CanvasChange, CanvasDocument, CanvasDropRule, CanvasNodeKinds, CanvasNodeProps, CanvasTone, Point, Size } from "./types.ts";
import "./canvas.css";

type Handled = "document" | "onChange" | "history" | "kinds" | "tools" | "dropRule" | "onKey" | "onMeasure" | "onEditEnd" | "onCopyData" | "onPasteData"
  | "onOpenNode" | "onOpenEdge" | "canConnect" | "onConnectBlank" | "edgeDefaults" | "snapToGrid" | "guides";

export interface MindMapProps extends Omit<CanvasProps, Handled> {
  root: MindTopic;
  /** 每个完整动作来一次。不给就只能看，但仍可收起展开。 */
  onChange?: (next: MindTopic, change: Omit<CanvasChange, "kind">) => void;
  history?: HistoryControls;
  /** 两侧、只向右、只向左、向下。 */
  direction?: MindDirection;
  levelGap?: number;
  siblingGap?: number;
  /** 主枝依次取这些颜色；主题自己的 tone 优先，并传给下面的。 */
  branchTones?: readonly CanvasTone[];
  /** 只看时双击或 Enter。 */
  onOpenTopic?: (topic: MindTopic) => void;
}

interface TopicData {
  text: string;
  note?: string;
  depth: number;
  side: MindSide;
  tone: CanvasTone;
  children: number;
  hidden: number;
  collapsed: boolean;
  words: CanvasText;
  toggle: () => void;
  add: () => void;
}

function TopicNode({ node, selected, editing, readOnly, update, finishEditing }: CanvasNodeProps<TopicData>) {
  const { text, note, depth, side, tone, children, hidden, collapsed, words, toggle, add } = node.data;
  const folds = depth > 0 && children > 0;
  return (
    <div className="du-canvas-topic" data-depth={Math.min(depth, 2)} data-side={side} data-tone={tone}>
      <InlineText value={text} editing={editing} label={words.topic} placeholder={depth === 0 ? words.topicCenter : words.topicNew}
        onCommit={(next) => update({ text: next.trim() })} onFinish={finishEditing} />
      {note && <small>{note}</small>}
      {folds && (
        <button type="button" tabIndex={-1} className="du-canvas-topic-fold" data-collapsed={collapsed ? "" : undefined}
          aria-label={collapsed ? words.topicUnfold(hidden) : words.topicFold} aria-expanded={!collapsed} onClick={toggle}>
          {collapsed ? hidden : <Icon name="minus" size="xs" />}
        </button>
      )}
      {selected && !readOnly && !editing && !collapsed && (
        <button type="button" tabIndex={-1} className="du-canvas-topic-add" data-past-fold={folds ? "" : undefined}
          aria-label={words.topicChild} onClick={add}><Icon name="plus" size="sm" /></button>
      )}
    </div>
  );
}

const topicKinds: CanvasNodeKinds = {
  topic: {
    component: TopicNode, label: "主题", editable: true, resize: "none", connectable: false, tones: true,
    minSize: { width: 40, height: 28 }, defaultSize: { width: 120, height: 36 },
  },
};

const branches: readonly CanvasTone[] = ["accent", "sage", "sky", "sand", "plum"];
const glideTime = 200;
const noSizes: ReadonlyMap<string, Size> = new Map();
const arrows: Readonly<Record<string, Direction>> = { ArrowUp: "up", ArrowRight: "right", ArrowDown: "down", ArrowLeft: "left" };

const guessSize = (topic: MindTopic, depth: number): Size => ({
  width: Math.min(260, Math.max(64, topic.text.length * 15 + 32)), height: depth === 0 ? 50 : topic.note ? 54 : 36,
});

/** 位置变了就滑过去；换了布局方向或还没量好时直接到位。 */
function useGlide(target: ReadonlyMap<string, Point>, scene: string, ready: boolean): ReadonlyMap<string, Point> {
  const still = useReducedMotion();
  const [shown, setShown] = useState({ scene, points: target });
  const latest = useRef(shown);
  const wasReady = useRef(false);
  const frame = useRef(0);
  useEffect(() => () => cancelAnimationFrame(frame.current), []);
  useLayoutEffect(() => {
    cancelAnimationFrame(frame.current);
    const show = (points: ReadonlyMap<string, Point>) => {
      latest.current = { scene, points };
      setShown(latest.current);
    };
    const from = latest.current;
    const moves = from.points !== target && [...target].some(([id, to]) => {
      const at = from.points.get(id);
      return at !== undefined && (Math.abs(at.x - to.x) > 0.5 || Math.abs(at.y - to.y) > 0.5);
    });
    if (from.points === target && from.scene === scene) return;
    if (still || !moves || !wasReady.current || from.scene !== scene) {
      if (ready) wasReady.current = true;
      show(target);
      return;
    }
    const start = performance.now();
    const step = (now: number) => {
      const passed = Math.min(1, Math.max(0, (now - start) / glideTime));
      const eased = 1 - (1 - passed) ** 3;
      show(passed === 1 ? target : new Map<string, Point>([...target].map(([id, to]) => {
        const at = from.points.get(id);
        return [id, at ? { x: at.x + (to.x - at.x) * eased, y: at.y + (to.y - at.y) * eased } : to];
      })));
      if (passed < 1) frame.current = requestAnimationFrame(step);
    };
    frame.current = requestAnimationFrame(step);
  }, [target, scene, ready, still]);
  return shown.scene === scene ? shown.points : target;
}

interface MindActions {
  addChild: (id: string) => void;
  addSibling: (id: string) => void;
  toggle: (id: string) => void;
  remove: (ids: readonly string[]) => void;
  paint: (ids: readonly string[], tone: CanvasTone) => void;
}

const MindContext = createContext<{ root: MindTopic; actions: MindActions } | null>(null);

/**
 * 思维导图：位置全由布局算，拖动是换位置（到里面、到前后），不是随手摆。
 * 选中主题后 Tab 加下级、Enter 加同级；先按 Esc 取消选中，Tab 就照常离开画布。
 */
export function MindMap({
  root, onChange, history, direction = "both", levelGap, siblingGap, branchTones = branches, onOpenTopic,
  readOnly = false, text: ownText, className, children, ref, status, ...rest
}: MindMapProps) {
  const words = useMemo<CanvasText>(() => ({ ...canvasText, ...ownText }), [ownText]);
  const canvas = useRef<CanvasHandle>(null);
  const editable = !readOnly && onChange !== undefined;
  const [sizes, setSizes] = useState(noSizes);
  // Folding while reading is the reader's own view, not a change to the map.
  const [folds, setFolds] = useState<ReadonlyMap<string, boolean>>(new Map());
  const seen = useMemo(() => {
    let next = root;
    if (!editable) for (const [id, collapsed] of folds) next = updateTopic(next, id, (topic) => ({ ...topic, collapsed }));
    return next;
  }, [root, folds, editable]);
  const latest = useRef(root);
  useLayoutEffect(() => { latest.current = root; });
  const fresh = useRef<{ id: string; before: MindTopic; after: MindTopic; parent: string } | null>(null);
  useImperativeHandle(ref, () => canvas.current!, []);

  const change = (next: MindTopic, what: Omit<CanvasChange, "kind">) => {
    if (!editable || next === latest.current) return;
    latest.current = next;
    onChange?.(next, what);
  };

  const insert = (parent: string, index: number | undefined) => {
    if (!editable) return;
    const topic = newTopic();
    const before = latest.current;
    const after = insertTopic(before, parent, topic, index);
    change(after, { label: words.topicAdded, ids: [topic.id], merge: `new:${topic.id}` });
    fresh.current = { id: topic.id, before, after, parent };
    canvas.current?.select([topic.id]);
    canvas.current?.startEditing(topic.id);
  };

  const actions = useStable<MindActions>({
    addChild: (id) => insert(id, undefined),
    addSibling: (id) => {
      const at = findTopic(latest.current, id);
      if (at) insert(at.parent?.id ?? id, at.parent ? at.index + 1 : undefined);
    },
    toggle: (id) => {
      const topic = findTopic(seen, id)?.topic;
      if (!topic || topic.children.length === 0) return;
      if (!editable) {
        setFolds((old) => new Map(old).set(id, !topic.collapsed));
        return;
      }
      const label = topic.collapsed ? words.topicUnfold(countTopics(topic)) : words.topicFold;
      change(updateTopic(latest.current, id, (now) => ({ ...now, collapsed: !now.collapsed })), { label, ids: [id] });
    },
    remove: (ids) => {
      const gone = new Set(ids.filter((id) => id !== latest.current.id));
      const at = [...gone].map((id) => findTopic(latest.current, id)).find((found) => found !== null);
      if (!editable || !at?.parent) return;
      const rest = at.parent.children.filter((topic) => !gone.has(topic.id));
      const next = rest[Math.min(at.index, rest.length - 1)] ?? at.parent;
      change(removeTopics(latest.current, gone), { label: words.removed(gone.size), ids: [...gone] });
      canvas.current?.focusNode(findTopic(latest.current, next.id) ? next.id : latest.current.id);
      canvas.current?.announce(words.removed(gone.size));
    },
    paint: (ids, tone) => {
      let next = latest.current;
      for (const id of ids) next = updateTopic(next, id, (topic) => topic.tone === tone ? topic : { ...topic, tone });
      change(next, { label: words.styled, ids });
    },
  });

  // ---- layout ----

  const placements = useMemo(
    () => layoutMind(seen, (topic, depth) => sizes.get(topic.id) ?? guessSize(topic, depth), { direction, levelGap, siblingGap }),
    [seen, sizes, direction, levelGap, siblingGap],
  );
  const target = useMemo(
    () => new Map<string, Point>(placements.map(({ topic, rect }) => [topic.id, { x: Math.round(rect.x), y: Math.round(rect.y) }])), [placements],
  );
  const ready = placements.every(({ topic }) => sizes.has(topic.id));
  const points = useGlide(target, direction, ready);
  const placed = useRef(rest.viewport !== undefined || rest.defaultViewport !== undefined);
  useLayoutEffect(() => {
    // The canvas fitted the guessed layout; fit once more when the measured one is in place.
    if (placed.current || !ready || points !== target) return;
    placed.current = true;
    canvas.current?.fit(undefined, { maxZoom: 1, animate: false });
  });

  const document = useMemo<CanvasDocument>(() => {
    const tones = new Map<string, CanvasTone>();
    for (const { topic, depth, branch, parent } of placements) {
      tones.set(topic.id, topic.tone ?? (depth === 0 ? "neutral"
        : depth === 1 ? branchTones[branch % branchTones.length] ?? "neutral" : tones.get(parent!) ?? "neutral"));
    }
    return {
      nodes: placements.map(({ topic, rect, depth, side, parent }) => {
        const at = points.get(topic.id) ?? rect;
        const data: TopicData = {
          text: topic.text, note: topic.note, depth, side, tone: tones.get(topic.id)!, words,
          children: topic.children.length, hidden: topic.collapsed ? countTopics(topic) : 0, collapsed: topic.collapsed === true,
          toggle: () => actions.toggle(topic.id), add: () => actions.addChild(topic.id),
        };
        return { id: topic.id, type: "topic", x: at.x, y: at.y, parent: parent ?? undefined, deletable: depth > 0, label: topic.text || words.topicNew, data };
      }),
      edges: placements.flatMap(({ topic, depth, side, parent }) => parent === null ? [] : [{
        id: `${parent}>${topic.id}`, source: parent, target: topic.id, shape: "curve" as const, arrow: "none" as const,
        weight: depth === 1 ? 2.25 : 1.5, tone: tones.get(topic.id),
        sourcePort: side === "down" ? "bottom" : side, targetPort: side === "down" ? "top" : side === "left" ? "right" : "left",
      }]),
    };
  }, [placements, points, branchTones, words, actions]);

  const first = useRef(true);
  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    canvas.current?.fit(undefined, { maxZoom: 1 });
  }, [direction]);

  // ---- what the canvas reports ----

  const onCanvasChange = (next: CanvasDocument, { kind, ...what }: CanvasChange) => {
    if (kind === "remove") {
      change(removeTopics(latest.current, new Set(what.ids)), what);
      return;
    }
    if (kind !== "edit") return;
    const id = what.ids[0];
    const data = next.nodes.find((node) => node.id === id)?.data as TopicData | undefined;
    if (!data) return;
    const isNew = fresh.current?.id === id;
    change(updateTopic(latest.current, id, (topic) => topic.text === data.text ? topic : { ...topic, text: data.text }),
      isNew ? { label: words.topicAdded, ids: [id], merge: `new:${id}`, within: Number.POSITIVE_INFINITY } : what);
  };

  const onEditEnd = (id: string) => {
    const made = fresh.current;
    if (made?.id !== id) return;
    fresh.current = null;
    const topic = findTopic(latest.current, id)?.topic;
    if (!topic || topic.text || topic.children.length > 0) return;
    change(latest.current === made.after ? made.before : removeTopics(latest.current, new Set([id])),
      { label: words.removed(1), ids: [id], merge: `new:${id}`, within: Number.POSITIVE_INFINITY });
    canvas.current?.focusNode(made.parent);
  };

  const dropRule = useMemo<CanvasDropRule>(() => ({
    horizontal: direction === "down",
    isFixed: (id) => id === latest.current.id,
    accepts: (ids, { id, placement }) =>
      (placement === "inside" || id !== latest.current.id) && ids.every((moving) => !isWithin(latest.current, moving, id)),
    onDrop: (ids, { id, placement }) => {
      let next = latest.current;
      // Several dropped behind one topic keep their order.
      for (const moving of placement === "after" ? [...ids].reverse() : ids) next = moveTopic(next, moving, id, placement);
      change(next, { label: words.topicMoved, ids });
    },
  }), [direction, words, editable, onChange]);

  const onKey = (event: KeyboardEvent<HTMLDivElement>, selection: readonly string[], on: CanvasActions): boolean => {
    const id = selection.at(-1);
    const topic = id === undefined ? null : findTopic(seen, id)?.topic ?? null;
    const command = event.ctrlKey || event.metaKey;
    const onButton = (event.target as Element).closest("button") !== null;
    const way = arrows[event.key];
    if (command) {
      if (event.key.toLowerCase() !== "d" || !editable) return false;
      const at = id === undefined ? null : findTopic(latest.current, id);
      if (!at?.parent) return true;
      const copy = copyTopic(at.topic);
      change(insertTopic(latest.current, at.parent.id, copy, at.index + 1), { label: words.duplicated(1), ids: [copy.id] });
      on.focusNode(copy.id);
      return true;
    }
    if (way) {
      const by = way === (direction === "down" ? "left" : "up") ? -1 : way === (direction === "down" ? "right" : "down") ? 1 : 0;
      if (event.altKey && by !== 0 && editable && id) change(shiftTopic(latest.current, id, by), { label: words.topicMoved, ids: [id] });
      else if (!event.altKey) on.focusToward(way, event.shiftKey);
      return true;
    }
    if (event.altKey || !topic || !id) return false;
    if (event.key === ".") {
      actions.toggle(id);
      return true;
    }
    if (!editable) {
      if (event.key !== "Enter" || onButton) return false;
      onOpenTopic?.(topic);
      return true;
    }
    if (event.key === "Tab" && !event.shiftKey) actions.addChild(id);
    else if (event.key === "Enter" && !onButton) actions.addSibling(id);
    else if (event.key === " " && !onButton) on.startEditing(id);
    else if (event.key === "Delete" || event.key === "Backspace") actions.remove(selection);
    // Links and stacking belong to the free canvas.
    else return ["c", "e", "[", "]"].includes(event.key);
    return true;
  };

  const picked = (selection: readonly string[]): MindTopic[] => selection
    .filter((id) => !selection.some((other) => other !== id && isWithin(latest.current, other, id)))
    .flatMap((id) => findTopic(latest.current, id)?.topic ?? []);

  const context = useMemo(() => ({ root: seen, actions }), [seen, actions]);
  return (
    <MindContext value={context}>
      <Canvas {...rest} ref={canvas} className={cx("du-canvas-mind", direction === "down" && "du-canvas-mind-down", className)} document={document} onChange={editable ? onCanvasChange : undefined}
        history={history} kinds={topicKinds} tools={viewTools} text={ownText} readOnly={readOnly} status={status} dropRule={dropRule}
        onKey={onKey} onMeasure={setSizes} onEditEnd={onEditEnd}
        onOpenNode={onOpenTopic && ((node) => {
          const topic = findTopic(seen, node.id)?.topic;
          if (topic) onOpenTopic(topic);
        })}
        onCopyData={(selection, data) => {
          data.setData("text/plain", picked(selection).map((topic) => topicToOutline(topic)).join("\n"));
          return true;
        }}
        onPasteData={(data, _point, selection) => {
          const topics = outlineToTopics(data.getData("text/plain"));
          if (topics.length === 0) return false;
          const chosen = selection.at(-1);
          const under = chosen !== undefined && findTopic(latest.current, chosen) ? chosen : latest.current.id;
          let next = latest.current;
          for (const topic of topics) next = insertTopic(next, under, topic);
          const count = topics.reduce((sum, topic) => sum + 1 + countTopics(topic), 0);
          change(next, { label: words.topicPasted(count), ids: topics.map((topic) => topic.id) });
          canvas.current?.announce(words.topicPasted(count));
          return true;
        }}>
        {children}
      </Canvas>
    </MindContext>
  );
}

/** 所选主题旁的一条工具：加下级、加同级、收起、颜色、删除。放在 MindMap 里面。 */
export function MindMapBar({ tones = canvasTones }: { tones?: readonly CanvasTone[] }) {
  const { selection, busy, editing, editable } = useCanvas();
  if (!editable || busy || editing !== null || selection.length === 0) return null;
  return <TopicBar key={selection.join("\n")} tones={tones} />;
}

function TopicBar({ tones }: { tones: readonly CanvasTone[] }) {
  const mind = use(MindContext);
  const { selection, nodes, rects, text, actions: canvas } = useCanvas();
  const { strip, keep } = useKeepFocus();
  const [coloring, setColoring] = useState(false);
  const id = selection[selection.length - 1];
  const bounds = rects.get(id);
  const at = mind && findTopic(mind.root, id);
  if (!mind || !bounds || !at) return null;
  const { actions } = mind;
  const single = selection.length === 1;
  const center = at.parent === null;
  return (
    <CanvasFloat bounds={bounds} gap={16} onKeyDown={(event) => {
      if (event.key !== "Escape" || event.isDefaultPrevented()) return;
      event.preventDefault();
      if (coloring) {
        setColoring(false);
        keep();
      } else {
        canvas.focusNode(id);
      }
    }}>
      <ToolStrip ref={strip} label={text.selectionBar} data-size="compact">
        <ToneButtons tones={tones} value={(nodes.get(id)?.data as TopicData | undefined)?.tone} open={coloring} onOpenChange={setColoring}
          onPick={(tone) => {
            actions.paint(selection, tone);
            setColoring(false);
            keep();
          }} />
        {!coloring && (
          <>
            <StripRule />
            {single && <ToolButton icon={<Icon name="plus" size="md" />} label={text.topicChild} shortcut="tab" onPress={() => actions.addChild(id)} />}
            {single && !center && (
              <ToolButton icon={<Icon name="arrowDown" size="md" />} label={text.topicSibling} shortcut="enter" onPress={() => actions.addSibling(id)} />
            )}
            {single && !center && at.topic.children.length > 0 && (
              <ToolButton icon={<Icon name={at.topic.collapsed ? "expand" : "shrink"} size="md" />} shortcut="."
                label={at.topic.collapsed ? text.topicUnfold(countTopics(at.topic)) : text.topicFold} onPress={() => actions.toggle(id)} />
            )}
            {!center && (
              <>
                <StripRule />
                <ToolButton icon={<Icon name="trash" size="md" />} label={text.remove} shortcut="delete" danger onPress={() => actions.remove(selection)} />
              </>
            )}
          </>
        )}
      </ToolStrip>
    </CanvasFloat>
  );
}
