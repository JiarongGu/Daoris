/*
  旁边的阅读区：上面是它是什么、从哪句话来，中间是内容，底下一行始终在，说清截到哪里、成没成、后面又有什么。
  做完、失败、来了新的一项都只改底下那行，不往内容上面塞东西，正在看的那一行就不会动。
*/
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useCallback, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode, type UIEvent, type WheelEvent } from "react";
import { Button, IconButton, TextButton } from "../../foundation/Button.tsx";
import { useWidth, useMergedRef } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { Duration, Timestamp } from "../../foundation/Time.tsx";
import { Truncate } from "../../foundation/Text.tsx";
import { useWords as useSharedWords } from "../../foundation/words.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu";
import { useReading } from "../core/content.ts";
import { describe, folderOf, isCut, isFileName, useExtent } from "../core/facts.ts";
import { isChangeOnly, isDelivery, isLive, isTrouble, outputsOf, seriesOf, whyOutdated } from "../core/gather.ts";
import { ActProblem, OutputActs, useOutputActs } from "../parts/Acts.tsx";
import { ReviewableChanges } from "../parts/Changes.tsx";
import { ExtentNote } from "../parts/ExtentNote.tsx";
import { iconOf, OutputMark } from "../parts/Mark.tsx";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import { OutputBody } from "./OutputBody.tsx";
import { ReaderSlot } from "./slot.ts";
import "../styles/parts.css";
import "../styles/reader.css";

export interface OutputReaderProps extends RootProps<HTMLElement> {
  item: OutputItem;
  /** 现在看得见。看不见的留在原处，只是不去取内容。 */
  active?: boolean;
  /** 给了就有返回按钮。 */
  onBack?: (() => void) | undefined;
  /** 在一串里前后翻：第几项，一共几项。不给就没有翻页按钮。 */
  steps?: { at: number; total: number; onStep: (by: 1 | -1) => void } | undefined;
  /** 地方小：不显示翻页、来源和部件自己的工具栏。 */
  tight?: boolean;
  /** 接在“更多”后面的，例如浮起和收起。 */
  more?: MenuEntryList;
  /** 标题右边另外的按钮，例如关闭。 */
  end?: ReactNode;
}

const upward = new Set(["ArrowUp", "PageUp", "Home", " "]);

export function OutputReader({ item, active = true, onBack, steps, tight, more = [], end, className, style, ref }: OutputReaderProps) {
  const words = useWords();
  const { locale } = useSharedWords();
  const { store, handlers, all, allTurns } = useOutputParts();
  const { view, made, latest, ahead, open, follow, hold, change } = useOutputs();
  const acting = useOutputActs(item);
  const { act, can, run } = acting;
  const reading = useReading(store, item, handlers.onLoad, words.failed, active);
  const { piece } = reading;
  const extent = useExtent(piece?.content, piece?.extent);
  const live = isLive(item);
  // 交出来的东西整份都在眼前，就不用交代看到了多少；名字就是文件名的，放在哪里也已经写在名字下面。
  const plain = isDelivery(item) && !live && !isCut(extent);
  // 留在后台的可能是别的会话的，所以照它自己的会话去找。
  const ask = allTurns.find((turn) => turn.session === item.session && turn.id === item.turn)?.ask;
  const versions = seriesOf(item, outputsOf(all, item.session)), told = [whyOutdated(item, versions, words.outdated), describe(item, words, locale, versions)].filter(Boolean).join(" · ");
  // 看的是文件本身时，旁边就能去看这次改了哪几行。
  const own = made.flatMap((one) => [one, ...one.earlier]).find((one) => one.item === item && !isChangeOnly(one));
  const [file, setFile] = useState(view.file);
  if (active && view.file !== undefined && view.file !== file) setFile(view.file);
  const chosen = active && !view.following;
  const newer = chosen && ahead > 0 && latest?.id !== item.id;
  const elsewhere = chosen && !newer && latest && isLive(latest) && latest.id !== item.id;

  // 内容自己带着一排动作时，那一排放到标题右边，这里的取回、带回和复制位置就不再重复。
  const root = useRef<HTMLElement>(null), width = useWidth(root);
  const outer = useMergedRef(root, ref);
  const [actions, setActions] = useState<HTMLElement | null>(null), [said, setSaid] = useState<HTMLElement | null>(null), [taken, setTaken] = useState(0);
  const take = useCallback(() => { setTaken((n) => n + 1); return () => setTaken((n) => n - 1); }, []);
  const most = tight || width > 0 && width < 420 ? 1 : width > 0 && width < 560 ? 3 : undefined;
  const slot = useMemo(() => ({ actions, said, most, more: [...handlers.menu?.(item) ?? [], { type: "separator" as const }, ...more], take }), [actions, said, most, handlers, item, more, take]);

  // 从末尾一截换成完整的，前面忽然多出几千行：按离末尾多远还原，眼前的行不动。
  const spot = useRef<{ node: HTMLElement; left: number } | null>(null);
  const keep = (event: UIEvent<HTMLElement>) => {
    const node = event.target;
    if (node instanceof HTMLElement && node.scrollHeight > node.clientHeight) spot.current = { node, left: node.scrollHeight - node.scrollTop };
  };
  useLayoutEffect(() => {
    const was = spot.current;
    if (reading.whole && extent?.part === "tail" && was?.node.isConnected) was.node.scrollTop = was.node.scrollHeight - was.left;
    // 只在换成完整的那一刻。
  }, [reading.whole]);

  // 跟着看的时候，往上翻、选字、按进内容，都算要停下来看。
  const wheel = (event: WheelEvent) => { if (event.deltaY < 0 || !live) hold(); };
  const pressed = (event: KeyboardEvent) => { if (upward.has(event.key) || !live && event.key !== "Tab" && event.key !== "Escape") hold(); };

  return (
    <article style={style} ref={outer} className={cx("du-outputs-reader", className)} data-output={item.id} data-state={item.state} aria-label={item.title} tabIndex={-1}>
      <header className="du-outputs-reader-head">
        {onBack && <IconButton size="sm" icon="chevronLeft" label={words.back} onClick={onBack} />}
        <span className="du-outputs-reader-icon">{item.state === "done" ? <Icon name={iconOf(item)} size="md" /> : <OutputMark item={item} size="md" />}</span>
        <div className="du-outputs-reader-words">
          <h3><Truncate at={isFileName(item) ? "middle" : "end"}>{item.title}</Truncate></h3>
          <p>
            {(item.state !== "done" || told) && <span className="du-outputs-nowrap">{item.state !== "done" && <b data-trouble={isTrouble(item) || undefined}>{words.states[item.state]}</b>}{told}</span>}
            {item.startedAt !== undefined && (live || item.endedAt !== undefined) && <Duration since={item.startedAt} until={live ? undefined : item.endedAt} />}
            {!live && item.endedAt !== undefined && !tight && <Timestamp at={item.endedAt} />}
            {own?.change && <ReviewableChanges named added={own.change.added} removed={own.change.removed} path={own.change.path} onReview={() => open(own.review!.id, own.change!.path)} />}
            {ask && !tight && (can.reveal ? <TextButton tone="neutral" icon="reply" busy={act.busy === "reveal"} hint={words.reveal} aria-label={words.revealed(ask)} onClick={() => void run.reveal()}><span className="du-outputs-ellipsis">{ask}</span></TextButton>
              : <span className="du-outputs-ellipsis">{words.revealed(ask)}</span>)}
          </p>
        </div>
        <div className="du-outputs-reader-acts">
          {versions.length > 1 && !tight && <Menu label={words.versions} align="end" entries={versions.map((one, n) => ({ id: one.id, label: words.version(one.version ?? n + 1), checked: one.id === item.id, description: one.note, onSelect: () => open(one.id) })).reverse()}
            trigger={<Button size="xs" variant="soft" end="chevronDown" aria-label={words.versions}>{words.version(item.version ?? versions.indexOf(item) + 1)}</Button>} />}
          <OutputActs acting={acting} reveal={!ask || !!tight} whole={!taken} more={taken ? [] : more} />
          <span ref={setActions} className="du-outputs-reader-own" />
          {end}
        </div>
      </header>
      {!tight && item.address && live && (
        <div className="du-outputs-reader-from">
          {handlers.onOpenLink ? <TextButton icon="globe" hint={words.openAddress} onClick={() => handlers.onOpenLink?.(item.address!, item)}><span className="du-outputs-path">{item.address}</span></TextButton> : <span className="du-outputs-path">{item.address}</span>}
        </div>
      )}
      <ActProblem acting={acting} />
      <div ref={setSaid} className="du-outputs-reader-said" />
      <div className="du-outputs-reader-body" aria-busy={reading.refreshing || undefined} onScrollCapture={keep} {...(view.following && active ? { onWheelCapture: wheel, onPointerDownCapture: hold, onKeyDownCapture: pressed } : {})}>
        <ReaderSlot value={slot}><OutputBody item={item} reading={reading} acting={acting} tight={!!tight} file={file} onFile={(file) => { if (active) change({ file }); }} /></ReaderSlot>
      </div>
      <footer className="du-outputs-reader-foot">
        {piece && isTrouble(item) && item.state !== "gone" && (
          <div className="du-outputs-verdict" role="status"><Icon name="alert" size="md" /><span>{item.error ?? words.failedTitle}{item.exitCode !== undefined && `（${words.exit(item.exitCode)}）`}</span>
            {can.retry && <Button size="xs" icon="refresh" busy={act.busy === "retry"} onClick={() => void run.retry()}>{words.retry}</Button>}</div>
        )}
        {piece && item.state === "stopped" && (
          <div className="du-outputs-verdict" data-calm><Icon name="circleStop" size="md" /><span>{item.error ?? words.stoppedNote}</span>{can.retry && <Button size="xs" icon="refresh" busy={act.busy === "retry"} onClick={() => void run.retry()}>{words.retry}</Button>}</div>
        )}
        <div className="du-outputs-reader-line">
          {item.state !== "gone" && item.state !== "queued" && <ExtentNote extent={plain ? undefined : extent} place={tight || plain && folderOf(item) !== undefined ? undefined : item.place} live={live} onOpenPlace={can.place ? run.place : undefined} busy={reading.refreshing}
            error={piece ? reading.error : undefined} onWhole={reading.canWhole ? () => reading.load("whole") : undefined} />}
          {(newer || elsewhere) && <Button size="xs" variant="soft" tone="accent" end="arrowRight" className="du-outputs-newer" onClick={follow}>{newer ? words.ahead(ahead) : words.elsewhere}</Button>}
          {view.following && active && <span className="du-outputs-following" title={words.following}><i aria-hidden="true" />{words.follow}</span>}
          {!tight && steps && steps.total > 1 && (
            <span className="du-outputs-step">
              <IconButton size="xs" icon="chevronUp" label={words.previous} shortcut="alt+up" disabled={steps.at <= 1} onClick={() => steps.onStep(-1)} />
              <span className="du-outputs-quiet">{words.position(steps.at, steps.total)}</span>
              <IconButton size="xs" icon="chevronDown" label={words.next} shortcut="alt+down" disabled={steps.at >= steps.total} onClick={() => steps.onStep(1)} />
            </span>
          )}
        </div>
      </footer>
    </article>
  );
}
