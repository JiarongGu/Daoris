/*
  发送与停下。两件事永远是两个按钮：对方在忙时，停下一直在，写了东西才多出发送，
  不会有人想补一句话却按掉了正在做的事。
*/
import { useRef, useState, type ReactNode } from "react";
import { Hint } from "../../foundation/Hint.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { momentText } from "../core/format.ts";
import { Layer } from "../core/Layer.tsx";
import { EntryMenu } from "../parts/EntryMenu.tsx";
import type { ComposerActivity, SendHow, SendLater, ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { useComposer } from "./context.ts";
import "../styles/send.css";

export interface SendButtonProps extends RootProps<HTMLElement> {
  label: string;
  /** 不能按的原因。仍可聚焦，停在上面能看到。 */
  blocked?: string;
  /** 整条输入栏停用，没有别的原因可说。 */
  disabled?: boolean;
  busy?: boolean;
  icon?: IconName;
  shortcut?: string;
  onClick: () => void;
  size?: "sm" | "md";
}

export function SendButton({ label, blocked, disabled, busy, icon = "arrowUp", shortcut, onClick, size = "md", className, style, ref }: SendButtonProps) {
  return (
    <Hint className={className} style={style} ref={ref} content={blocked || label} shortcut={blocked ? undefined : shortcut}>
      <button type="button" className="du-prompt-send" data-size={size} aria-label={label} aria-disabled={blocked || disabled || busy ? true : undefined} aria-busy={busy || undefined}
        onMouseDown={event => event.preventDefault()} onClick={() => { if (!busy && !disabled) onClick(); }}>
        {busy ? <Spinner size="md" /> : <Icon name={icon} size={size === "sm" ? "md" : "lg"} />}
      </button>
    </Hint>
  );
}

export function StopButton({ stopping, onClick, size = "md", shortcut, className, style, ref }: { stopping?: boolean; onClick: () => void; size?: "sm" | "md"; shortcut?: string } & RootProps<HTMLElement>) {
  const words = usePromptWords();
  const label = stopping ? words.send.stopping : words.send.stop;
  return (
    <Hint className={className} style={style} ref={ref} content={label} shortcut={stopping ? undefined : shortcut}>
      <button type="button" className="du-prompt-stop" data-size={size} data-stopping={stopping || undefined} aria-label={label} aria-disabled={stopping || undefined}
        onMouseDown={event => event.preventDefault()} onClick={() => { if (!stopping) onClick(); }}>
        <span aria-hidden="true" />
      </button>
    </Hint>
  );
}

const icons: Record<SendHow, IconName> = { send: "arrowUp", queue: "layers", steer: "merge", interrupt: "bolt" };

export interface SendControlProps extends RootProps {
  /** 对方正忙时能用的送法，默认排队、中途告诉、打断。只有一种就不出现选择。 */
  ways?: readonly Exclude<SendHow, "send">[];
  /** 稍后发送的时刻。 */
  later?: readonly SendLater[];
  /** 自己选一个时刻，交给应用的日期选择。 */
  onPickTime?: () => void;
  pickTimeLabel?: string;
  /** 什么都没写时，发送的位置换成这个，例如语音通话。 */
  idle?: ReactNode;
  size?: "sm" | "md";
}

const everyWay = ["queue", "steer", "interrupt"] as const;

export function SendControl({ ways = everyWay, later = [], onPickTime, pickTimeLabel, idle, size = "md", className, style, ref }: SendControlProps) {
  const words = usePromptWords();
  const { activity, disabled, blocked, filled, sending, submit, stop, how, alternate, sendKey } = useComposer();
  const anchor = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const running = activity === "running" || activity === "stopping";
  const now = useNow(open ? 30_000 : 0);
  const label = (way: SendHow) => words.send.how[way][0];

  const entries: ToolEntry[] = [
    ...(running ? ways.map((way): ToolEntry => ({
      id: way, label: label(way), description: words.send.how[way][1], icon: icons[way], onSelect: () => submit(way),
      ...(way === how ? { shortcut: sendKey === "enter" ? "enter" : "mod+enter" } : way === alternate ? { shortcut: sendKey === "enter" ? "mod+enter" : "mod+shift+enter" } : {}),
    })) : []),
    ...(later.length || onPickTime ? [
      ...(running && ways.length ? [{ type: "line", id: "line" } as const] : []),
      { type: "heading", id: "later", label: words.send.later } as const,
      ...later.map((option): ToolEntry => ({ id: option.id, label: option.label, description: option.description ?? momentText(option.at, now, words), icon: "clock", onSelect: () => submit(how, option.at) })),
      ...(onPickTime ? [{ id: "pick", label: pickTimeLabel ?? `${words.budget.custom}…`, icon: "calendar", onSelect: onPickTime } as const] : []),
    ] : []),
  ];
  const choosing = filled && !disabled && !blocked && !sending && entries.length > (running && !later.length && !onPickTime ? 1 : 0);
  const showSend = !running || filled;
  return (
    <div style={style} ref={ref} className={cx("du-prompt-send-control", choosing && "du-prompt-send-split", className)}>
      {running && stop && <StopButton stopping={activity === "stopping"} onClick={stop} size={size} shortcut="esc" />}
      {!running && !filled && idle !== undefined ? idle : showSend && (
        <span className="du-prompt-send-pair">
          <SendButton label={sending ? words.send.sending : label(how)} blocked={blocked} disabled={disabled} busy={sending} size={size} shortcut={sendKey} onClick={() => submit()} />
          {choosing && (
            <button ref={anchor} type="button" className="du-prompt-send-more" data-size={size} aria-label={words.send.choose} aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(!open)}>
              <Icon name="chevronDown" size="sm" />
            </button>
          )}
        </span>
      )}
      <Layer open={open && choosing} onClose={() => setOpen(false)} anchor={anchor} label={words.send.choose} width={284} align="end">
        <EntryMenu label={words.send.choose} entries={entries} onClose={() => setOpen(false)} />
      </Layer>
    </div>
  );
}

/** 对方在忙时给读屏和旁人看的一句，也可以接在外框下面。 */
export function ActivityWords({ activity, className, style, ref }: { activity: ComposerActivity } & RootProps<HTMLSpanElement>) {
  const words = usePromptWords();
  return activity === "running" ? <span className={className} style={style} ref={ref} role="status">{words.send.working}</span> : activity === "stopping" ? <span className={className} style={style} ref={ref} role="status">{words.send.stopping}</span> : null;
}
