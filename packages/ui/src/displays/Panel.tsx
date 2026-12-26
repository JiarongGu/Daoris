import { useId, useLayoutEffect, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent, type ReactNode } from "react";
import { floating } from "../navigation/core/layers.tsx";
import { Menu } from "../navigation/overlay/Menu.tsx";
import { useActing, type Acting } from "../foundation/act.ts";
import { Button, IconButton } from "../foundation/button.tsx";
import { Collapse } from "../foundation/disclosure.tsx";
import { Empty } from "../foundation/empty.tsx";
import { Callout, toneIcon } from "../foundation/feedback.tsx";
import { isTyping } from "../foundation/focus.ts";
import type { Moment } from "../foundation/format.ts";
import { useControlled } from "../foundation/hooks.ts";
import { Icon, renderIcon, type IconName } from "../foundation/icon.tsx";
import { Loading } from "../foundation/loading.tsx";
import { StatusDot } from "../foundation/status.tsx";
import { Timestamp } from "../foundation/time.tsx";
import { cx, isComposing } from "../foundation/utils.ts";
import { DisplayBlocks } from "./Blocks.tsx";
import { DisplayBoundary } from "./Boundary.tsx";
import { useKept } from "./core.ts";
import { DisplayLink, SpotContext, useHost } from "./host.tsx";
import type { Display, DisplayAction, DisplayActionName, DisplayBlock, DisplayOpenReason } from "./types.ts";
import "./displays.css";

/** 宿主可以在一个面板里自己加的东西。 */
export interface DisplayExtras {
  /** 标题前面，默认是显示自己的图标。 */
  start?: ReactNode;
  /** 标题右侧，在时间之前。 */
  end?: ReactNode;
  /** 内容上方，例如筛选。 */
  header?: ReactNode;
  /** 内容下方，例如反馈。 */
  footer?: ReactNode;
}

export interface DisplayPanelProps extends DisplayExtras {
  display: Display;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean, reason: DisplayOpenReason) => void;
  /** line 是列表里的一行；card 有边框，可以单独放；bare 没有标题也不能收起，放在标签页、浮层里。 */
  variant?: "line" | "card" | "bare";
  /** 标题在大纲里是第几级。 */
  level?: 2 | 3 | 4 | 5 | 6;
  className?: string;
}

const actionIcon: Record<DisplayActionName, IconName> = { refresh: "refresh", stop: "stop", resume: "play", dismiss: "close" };

function useActions(display: Display): DisplayAction[] {
  const { act, words } = useHost();
  return useMemo(() => act && display.actions
    ? display.actions.map((action) => typeof action === "string" ? { id: action, label: words.actions[action], icon: actionIcon[action] } : action)
    : [], [act, display.actions, words]);
}

type Run = (action: DisplayAction) => void;

/** 两件以内直接摆出来，再多就留第一件，其余收进菜单。 */
function Actions({ actions, acting, run }: { actions: readonly DisplayAction[]; acting: Acting; run: Run }) {
  const { words } = useHost();
  const direct = actions.length > 2 ? actions.slice(0, 1) : actions;
  const rest = actions.slice(direct.length);
  return (
    <>
      {direct.map((action) => {
        const state = {
          busy: acting.busy === action.id, onClick: () => run(action), tone: action.tone,
          ...(action.disabled ? action.hint ? { disabledReason: action.hint } : { disabled: true } : {}),
        };
        return action.icon
          ? <IconButton key={action.id} {...state} size="sm" icon={action.icon} label={action.label} hint={action.hint ?? action.label} />
          : <Button key={action.id} {...state} size="xs" variant="ghost" hint={action.hint}>{action.label}</Button>;
      })}
      {rest.length > 0 && (
        <Menu align="end" label={words.more} trigger={<IconButton size="sm" icon="more" label={words.more} busy={rest.some((action) => action.id === acting.busy)} />}
          entries={rest.map((action) => ({
            id: action.id, label: action.label, icon: action.icon, danger: action.tone === "danger",
            disabled: action.disabled, description: action.hint, onSelect: () => run(action),
          }))} />
      )}
    </>
  );
}

/** 现在处在哪一步：正在更新的有一点动静，停了、结束了、撤回了的写出来。 */
function Stamp({ display, lively }: { display: Display; lively: boolean }) {
  const { words } = useHost();
  const state = display.state ?? "idle";
  const said = state === "done" || state === "stopped" || state === "withdrawn";
  return (
    <span className="du-displays-stamp">
      {said ? <span>{words.states[state]}</span>
        : display.trouble ? <Icon name="warning" size="sm" label={words.trouble} className="du-displays-warn" />
          : state === "live" ? <StatusDot tone="accent" live={lively} size="sm" label={words.states.live} /> : null}
      {display.updatedAt !== undefined && <Timestamp at={display.updatedAt} className="du-displays-time" />}
    </span>
  );
}

interface Held { blocks: readonly DisplayBlock[] | undefined; at: Moment | undefined; seen: readonly DisplayBlock[] | undefined; missed: number }

/** 停在一份上慢慢看：来源照样更新，只是先不换到眼前，并数着之后又来了几次。 */
function useHold(blocks: readonly DisplayBlock[] | undefined, at: Moment | undefined) {
  const [held, setHeld] = useState<Held>();
  if (held && held.seen !== blocks) setHeld({ ...held, seen: blocks, missed: held.missed + 1 });
  return {
    held,
    hold: () => setHeld({ blocks, at, seen: blocks, missed: 0 }),
    release: () => setHeld(undefined),
  };
}

type Hold = ReturnType<typeof useHold>;

/** 按下“停止”“继续”“跟上最新”以后，按钮自己也不见了。焦点留在这个面板里，不掉回页面开头。 */
function useStay() {
  const panel = useRef<HTMLElement>(null);
  const last = useRef<Element>(undefined);
  useLayoutEffect(() => {
    if (!last.current || last.current.isConnected) return;
    last.current = undefined;
    if (document.activeElement && document.activeElement !== document.body) return;
    (panel.current?.querySelector<HTMLElement>(":scope > .du-displays-head [data-du-display-head]") ?? panel.current)?.focus({ preventScroll: true });
  });
  return { ref: panel, tabIndex: -1, onFocus: (event: FocusEvent) => { last.current = event.target; }, onBlur: () => { last.current = undefined; } };
}

function Body({ display, drawn, hold, actions, acting, run, header, footer: after }: Pick<DisplayExtras, "header" | "footer"> & {
  display: Display; drawn: readonly DisplayBlock[] | undefined; hold: Hold; actions: readonly DisplayAction[]; acting: Acting; run: Run;
}) {
  const { words } = useHost();
  const { state, trouble, content, source, target } = display;
  const stopped = state === "stopped";
  const own = content !== undefined && content !== null;
  const resume = stopped ? actions.find(({ id }) => id === "resume") : undefined;
  const waiting = drawn === undefined && !own && (state === "live" || state === "idle" || state === undefined);
  return (
    <div className="du-displays-body">
      {header}
      {(stopped || trouble) && (
        <Callout tone="warning" role="status" title={stopped ? words.states.stopped : words.trouble}
          actions={resume && <Button size="sm" icon={resume.icon} busy={acting.busy === resume.id} disabled={resume.disabled} onClick={() => run(resume)}>{resume.label}</Button>}>
          {trouble ?? words.stoppedNote}
        </Callout>
      )}
      {hold.held && (
        <div className="du-displays-held">
          <Icon name="pause" size="sm" />
          <span className="du-displays-held-words">
            {words.held}{hold.held.at !== undefined && <> · <Timestamp at={hold.held.at} format="time" /></>}
            {hold.held.missed > 0 && <span className="du-displays-missed">{words.missed(hold.held.missed)}</span>}
          </span>
          <Button size="xs" variant="soft" onClick={hold.release}>{words.release}</Button>
        </div>
      )}
      {own && <DisplayBoundary resetOn={[content]}>{content}</DisplayBoundary>}
      {waiting ? <Loading label={words.waiting} /> : drawn?.length ? <DisplayBlocks blocks={drawn} /> : !own && <Empty layout="line" title={words.nothing} />}
      {(target || source) && (
        <footer className="du-displays-foot">
          {source && <span className="du-displays-source">{words.from} {source.to ? <DisplayLink to={source.to}>{source.name}</DisplayLink> : source.name}</span>}
          {target && <DisplayLink button to={target.to} className="du-displays-target">{target.label ?? words.open}</DisplayLink>}
        </footer>
      )}
      {after}
    </div>
  );
}

function View({ display, open: given, defaultOpen = true, onOpenChange, variant = "card", level = 3, start, end, header, footer, className }: DisplayPanelProps) {
  const { act, words } = useHost();
  const id = useId();
  const head = useRef<HTMLButtonElement>(null);
  const [wanted, setOpen] = useControlled<boolean, [DisplayOpenReason]>(given, defaultOpen, onOpenChange);
  const acting = useActing(words.actionFailed);
  const actions = useActions(display);
  const blocks = useKept(display.blocks);
  const hold = useHold(blocks, display.updatedAt);
  const stay = useStay();

  const gone = display.state === "withdrawn";
  const bare = variant === "bare";
  const open = !gone && (bare || wanted);
  // 合上的面板停在合上时的样子，不为看不见的内容重画；打开的一刻换成最新。
  const seen = useRef(blocks);
  useLayoutEffect(() => { if (open) seen.current = blocks; });
  const drawn = hold.held ? hold.held.blocks : open ? blocks : seen.current;

  const run: Run = (action) => { if (act) void acting.run(action.id, () => act({ display, action: action.id })); };
  const shut = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Escape" || event.defaultPrevented || isComposing(event) || bare || !open) return;
    // 上面还浮着菜单、对话框，或者正在打字时，这一下不归面板。
    if (floating() || isTyping(event.target) || !event.currentTarget.contains(event.target as Node)) return;
    event.preventDefault();
    head.current?.focus();
    setOpen(false, "escape");
  };

  const mark = display.tone && display.tone !== "neutral" && display.tone !== "accent"
    ? <span className={cx("du-displays-tone", `du-foundation-status-${display.tone}`)}><Icon name={toneIcon[display.tone]} size="sm" /></span> : null;
  const icon = start ?? renderIcon(display.icon, "md");
  const canHold = open && (hold.held !== undefined || (display.state === "live" && Boolean(blocks?.length)));
  // 停了以后，“继续”写在说明旁边，不再占标题栏。
  const beside = open && display.state === "stopped" ? actions.filter((action) => action.id !== "resume") : actions;
  const tools = (
    <span className="du-displays-tools">
      {canHold && <IconButton size="sm" icon="pause" label={words.hold} pressed={hold.held !== undefined} onClick={hold.held ? hold.release : hold.hold} />}
      <Actions actions={beside} acting={acting} run={run} />
    </span>
  );
  const problem = acting.error !== undefined && <Callout tone="danger" live onDismiss={acting.clear} className="du-displays-problem">{acting.error}</Callout>;
  const body = <Body display={display} drawn={drawn} hold={hold} actions={actions} acting={acting} run={run} header={header} footer={footer} />;
  const shared = { ...stay, "data-variant": variant, "data-state": display.state ?? "idle", "data-open": open || undefined };

  if (gone) {
    return (
      <article {...shared} aria-labelledby={id} className={cx("du-displays-panel", className)}>
        <div className="du-displays-head">
          <span className="du-displays-press">
            <Icon name="undo" size="sm" className="du-displays-chevron" />
            <span className="du-displays-names"><span id={id} className="du-displays-title">{display.title}</span></span>
          </span>
          <Stamp display={display} lively={false} />
          {tools}
        </div>
        {problem}
      </article>
    );
  }
  if (bare) {
    return (
      <article {...shared} aria-label={display.title} className={cx("du-displays-panel", className)}>
        <div className="du-displays-bar">{start}{mark}{display.summary && <span className="du-displays-summary">{display.summary}</span>}{end}<Stamp display={display} lively />{tools}</div>
        {problem}
        {body}
      </article>
    );
  }
  const Title = `h${level}` as const;
  return (
    <article {...shared} aria-labelledby={id} className={cx("du-displays-panel", className)} onKeyDown={shut}>
      <div className="du-displays-head">
        <Title className="du-displays-heading">
          <button ref={head} type="button" data-du-display-head="" className="du-displays-press" aria-expanded={open} aria-controls={`${id}-body`} onClick={() => setOpen(!open, "press")}>
            <Icon name="chevronRight" size="sm" className="du-displays-chevron" />
            {icon && <span className="du-displays-icon">{icon}</span>}
            <span className="du-displays-names">
              <span id={id} className="du-displays-title">{display.title}</span>
              {(mark || display.summary) && <span className="du-displays-summary">{mark}{display.summary}</span>}
            </span>
          </button>
        </Title>
        {end}
        <Stamp display={display} lively={open} />
        {tools}
      </div>
      {problem}
      <Collapse open={open} lazy id={`${id}-body`}>{body}</Collapse>
    </article>
  );
}

/**
 * 一个显示。更新在原处进行，里面的排序、展开、滚动都留着；停了会说为什么，内容还在；出错只影响自己。
 * 正在更新时可以先停在一份上看，看完再跟上。Esc 收起，焦点回到标题。
 */
export function DisplayPanel(props: DisplayPanelProps) {
  const { display } = props;
  const { words } = useHost();
  const spot = useMemo(() => ({ display: display.id, path: [] }), [display.id]);
  return (
    <SpotContext value={spot}>
      <DisplayBoundary title={words.panelThrew(typeof display.title === "string" ? display.title : display.id)} resetOn={[display]}><View {...props} /></DisplayBoundary>
    </SpotContext>
  );
}
