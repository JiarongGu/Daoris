import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useEffect, useRef, type ReactNode } from "react";
import { Button, Callout, Clamp, ConfirmButton, CopyButton, cx, Icon, IconButton, InlineMessage, Menu, Spinner, useActing } from "../base.ts";
import type { Handled, ReturnDelivery, ReturnWay, SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { SourceChip } from "../window/AppMark.tsx";
import "./deliver.css";

export interface ReturnBarProps extends RootProps {
  target?: SourceApp;
  /** 放回去的办法，第一个是平常用的。空的就只能复制。 */
  ways: readonly ReturnWay[];
  /** 走到哪一步了，由宿主报告。不写就看来源现在的情形。 */
  delivery?: ReturnDelivery;
  /** 复制时给出的文字，取的是按下那一刻的内容。 */
  text: string | (() => string);
  onReturn: (way: string, options?: { force: boolean }) => Handled;
  /** 撤回刚才放进去的。 */
  onUndo?: () => Handled;
  /** 切到来源窗口。 */
  onLocate?: () => void;
  /** 还不能放回去的原因，例如正在写。 */
  disabledReason?: string;
  end?: ReactNode;
}

/** 来源的情形换成回送的情形。读得到但写不进、已经关掉的都放不回去。 */
export function deliveryState(target: SourceApp | undefined, delivery: ReturnDelivery | undefined, ways: number): ReturnDelivery["state"] {
  if (delivery && delivery.state !== "ready") return delivery.state;
  if (ways === 0 || target?.state === "gone" || target?.state === "readonly") return "unavailable";
  return target?.state === "changed" ? "conflict" : "ready";
}

/** 把结果放回来源应用。成功、冲突、失败都以宿主报告为准；放不回去时总还能复制。 */
export function ReturnBar({ target, ways, delivery, text, onReturn, onUndo, onLocate, disabledReason, end, className, style, ref }: ReturnBarProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const state = deliveryState(target, delivery, ways.length);
  const bar = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(bar, ref);
  const before = useRef(state);
  // 放回去的结果可能正好在滚动区外面，那一下要让人看见。
  useEffect(() => {
    if (before.current === "sending" && state !== "sending") bar.current?.scrollIntoView({ block: "nearest" });
    before.current = state;
  }, [state]);
  const name = target?.name ?? words.deliver.noSource;
  const [main, ...others] = ways;
  const run = (way: string, force = false) => { void acting.run(way, () => (force ? onReturn(way, { force }) : onReturn(way))); };
  const entries = (list: readonly ReturnWay[]): MenuEntryList => list.map((way) => ({
    id: way.id, label: way.label, icon: way.icon, description: way.unavailable ?? way.description, shortcut: way.shortcut, disabled: way.unavailable !== undefined, onSelect: () => run(way.id),
  }));
  const copy = <CopyButton value={text} variant="outline">{words.copy}</CopyButton>;
  const locate = onLocate && target?.state !== "gone" && <Button size="sm" variant="ghost" icon="arrowUpRight" onClick={onLocate}>{words.deliver.locate}</Button>;
  const going = acting.busy !== undefined;
  let body: ReactNode;
  if (state === "sending") {
    body = <span role="status" className="du-companion-return-say"><Spinner size="md" />{words.deliver.sending}</span>;
  } else if (state === "sent" || state === "undone") {
    body = (
      <>
        <InlineMessage tone={state === "sent" ? "success" : "neutral"} className="du-companion-return-say">{state === "sent" ? words.deliver.sent(name) : words.deliver.undone}</InlineMessage>
        {state === "sent" && delivery?.undoable && onUndo && <Button size="sm" variant="ghost" icon="undo" busy={acting.busy === ":undo"} onClick={() => { void acting.run(":undo", onUndo); }}>{words.deliver.undo}</Button>}
        {state === "undone" && main && <Button size="sm" busy={going} onClick={() => run(main.id)}>{main.label}</Button>}
        {locate}
      </>
    );
  } else if (state === "conflict" && main) {
    const safe = ways.filter((way) => way.id !== main.id);
    body = (
      <Callout live tone="warning" title={words.deliver.conflict} actions={
        <>
          {safe.slice(0, 1).map((way) => <Button key={way.id} size="sm" variant="solid" icon={way.icon} busy={acting.busy === way.id} disabledReason={disabledReason ?? way.unavailable} onClick={() => run(way.id)}>{way.label}</Button>)}
          <ConfirmButton size="sm" confirmLabel={words.deliver.forceSure} disabledReason={disabledReason} busy={acting.busy === main.id} onConfirm={() => run(main.id, true)}>{words.deliver.force}</ConfirmButton>
          {copy}{locate}
        </>
      }>
        {words.deliver.conflictDetail}
        {delivery?.current && <div className="du-companion-return-current"><span>{words.deliver.current}</span><Clamp lines={3}>{delivery.current}</Clamp></div>}
      </Callout>
    );
  } else if (state === "unavailable") {
    body = (
      <>
        <InlineMessage tone="warning" className="du-companion-return-say">{delivery?.error ?? (target?.state === "gone" ? words.deliver.gone : target?.state === "readonly" ? words.deliver.readonly : words.deliver.unavailable)}</InlineMessage>
        {copy}{locate}
      </>
    );
  } else {
    body = (
      <>
        {state === "failed" && <InlineMessage tone="danger" className="du-companion-return-say">{delivery?.error ?? words.deliver.failed}</InlineMessage>}
        {target && state !== "failed" && <SourceChip app={target} size="sm" onClick={onLocate} />}
        <span className="du-companion-return-spring" />
        {copy}
        {main && (
          <div role="group" aria-label={words.deliver.to(name)} className="du-companion-return-main">
            <Button size="sm" variant="solid" icon={state === "failed" ? "refresh" : main.icon} busy={going} disabledReason={disabledReason ?? main.unavailable} hint={main.description} shortcut={main.shortcut} onClick={() => run(main.id)}>
              {state === "failed" ? words.retry : main.label}
            </Button>
            {others.length > 0 && <Menu entries={entries(others)} label={words.deliver.ways} align="end" side="top" trigger={<IconButton size="sm" variant="solid" icon="chevronDown" label={words.deliver.ways} disabledReason={disabledReason} />} />}
          </div>
        )}
      </>
    );
  }
  return (
    <div style={style} ref={outer} role="group" aria-label={words.deliver.group} data-state={state} className={cx("du-companion-return", className)}>
      {body}{end}
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
    </div>
  );
}

export interface DeliveryMarkProps extends RootProps<HTMLSpanElement> { delivery: ReturnDelivery; }

/** 一条很短的状态，放在消息或历史旁边。 */
export function DeliveryMark({ delivery, className, style, ref }: DeliveryMarkProps) {
  const words = useCompanionWords();
  const { state } = delivery;
  if (state === "ready") return null;
  const tone = state === "sent" ? "success" : state === "failed" ? "danger" : state === "conflict" || state === "unavailable" ? "warning" : "neutral";
  return <InlineMessage ref={ref} style={style} tone={tone} live={false} className={className} icon={state === "sending" ? <Spinner size="sm" /> : state === "undone" ? <Icon name="undo" size="sm" /> : undefined}>{words.deliver.states[state]}</InlineMessage>;
}
