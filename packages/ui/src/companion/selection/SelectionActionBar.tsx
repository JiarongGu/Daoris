import type { RootProps } from "../../foundation/utils.ts";
import { useState, type KeyboardEvent } from "react";
import { Button, cx, firstFocusable, Floating, IconButton, InlineMessage, isComposing, isTyping, Menu, useActing, useRoving, type DismissReason, type MenuEntry } from "../base.ts";
import { QuickReply } from "../notice/QuickReply.tsx";
import type { Handled, Rect, SelectionAction, SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./selection.css";

export interface SelectionActionBarProps extends RootProps {
  actions: readonly SelectionAction[];
  onAction: (action: SelectionAction) => Handled;
  /** 直接露出几个，其余收进“更多”。默认 4。 */
  limit?: number;
  /** 不挑现成的做法，自己写一句要求。给了它才有“问一句”。 */
  onAsk?: (text: string) => Handled;
  /** 选区来自哪个应用。 */
  source?: SourceApp;
  /** 以后在这个应用里不再出现。 */
  onMute?: (source: SourceApp) => void;
  onDismiss?: () => void;
}

/** 选中文字之后的一小条做法：翻译、改写、解释、问一句。焦点在上面时按数字键直接选。 */
export function SelectionActionBar({ actions, onAction, limit = 4, onAsk, source, onMute, onDismiss, className, style, ref }: SelectionActionBarProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const [asking, setAsking] = useState(false);
  const [question, setQuestion] = useState("");
  const move = useRoving({ selector: "button" });
  const press = (action: SelectionAction) => { if (!action.unavailable) void acting.run(action.id, () => onAction(action)); };
  const shown = actions.slice(0, limit);
  const rest: MenuEntry[] = actions.slice(limit).map((action) => ({
    id: action.id, label: action.label, icon: action.icon, description: action.unavailable ?? action.description, shortcut: action.shortcut, disabled: action.unavailable !== undefined, onSelect: () => press(action),
  }));
  if (source && onMute) rest.push({ type: "separator" }, { id: ":mute", label: words.selection.mute(source.name), icon: "eyeOff", onSelect: () => onMute(source) });
  const keys = (event: KeyboardEvent<HTMLElement>) => {
    move(event);
    if (event.defaultPrevented || isComposing(event) || isTyping(event.target) || event.ctrlKey || event.metaKey || event.altKey) return;
    const action = /^[1-9]$/u.test(event.key) ? shown[Number(event.key) - 1] : undefined;
    if (!action) return;
    event.preventDefault();
    press(action);
  };
  if (asking && onAsk) {
    return (
      <div style={style} ref={ref} className={cx("du-companion-selection", "du-companion-selection-ask", className)}>
        <QuickReply autoFocus value={question} onChange={setQuestion} label={words.selection.ask} placeholder={words.selection.askHint} onSend={onAsk} onCancel={() => setAsking(false)} />
      </div>
    );
  }
  return (
    <div style={style} ref={ref} className={cx("du-companion-selection", className)}>
      <div role="toolbar" aria-label={words.selection.toolbar} className="du-companion-selection-bar" onKeyDown={keys}>
        {shown.map((action, at) => (
          <Button key={action.id} size="sm" variant="ghost" icon={action.icon} busy={acting.busy === action.id} disabledReason={action.unavailable} hint={action.description} aria-keyshortcuts={String(at + 1)}
            onClick={() => press(action)}>{action.label}</Button>
        ))}
        {onAsk && <Button size="sm" variant="ghost" icon="chat" onClick={() => setAsking(true)}>{words.selection.ask}</Button>}
        {rest.length > 0 && <Menu entries={rest} label={words.selection.more} align="end" trigger={<IconButton size="sm" icon="more" label={words.selection.more} />} />}
        {onDismiss && <IconButton size="sm" icon="close" label={words.selection.dismiss} onClick={onDismiss} />}
      </div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
    </div>
  );
}

export interface SelectionPopupProps extends Omit<SelectionActionBarProps, "onDismiss"> {
  open: boolean;
  /** 选区现在在哪里，按网页窗口算。每次滚动都会再问，所以给函数。 */
  anchor: () => Element | Rect | null;
  /** 从页面的哪一块叫出来的，浮层跟着它的日夜。 */
  from?: () => Element | null;
  side?: "top" | "bottom";
  /** 由快捷键叫出来时为真：焦点直接进到第一个做法。平常不抢焦点，原来的选区还在。 */
  keyed?: boolean;
  onDismiss: (reason: DismissReason) => void;
}

/** 贴着选区浮起来的工具条。Esc 或按到别处就收起。 */
export function SelectionPopup({ open, anchor, from, side = "top", keyed, onDismiss, className, ...bar }: SelectionPopupProps) {
  const words = useCompanionWords();
  return (
    <Floating open={open} anchor={anchor} from={from} side={side} align="center" gap={8} focus={keyed ? (panel) => firstFocusable(panel) : "none"} role="group" onDismiss={(reason) => onDismiss(reason)} className={cx("du-companion-selection-popup", className)}
      panel={{ "aria-label": words.selection.toolbar, onMouseDown: (event) => { if (!isTyping(event.target)) event.preventDefault(); } }}>
      <SelectionActionBar {...bar} />
    </Floating>
  );
}
