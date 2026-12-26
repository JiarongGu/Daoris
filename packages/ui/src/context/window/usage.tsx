import { useId, useState, type CSSProperties, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { cx } from "../../foundation/utils.ts";
import { compactNumber, percent } from "../core/text.ts";
import type { RootProps } from "../core/types.ts";
import { useContextWords, type ContextWords } from "../core/words.tsx";
import { hueStyle, Section } from "../parts/basics.tsx";
import { fitOf, fullnessOf, isRead, REST, sharesOf, usedTokens, type ContextShare, type ContextUsage } from "./types.ts";
import "../parts/parts.css";
import { Segments } from "../../foundation/segments.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import "./window.css";

/** 一段的颜色。没有分项的那一段是灰的，不占分类色。 */
export const tintOf = (share: ContextShare, at: number): CSSProperties => share.id === REST ? { "--_hue": "var(--du-faint)" } as CSSProperties : hueStyle(share.hue ?? (at % 8) + 1);

/** 没有分项的那一段怎么称呼、怎么解释。模型服务自己分过项时，剩下的是它没有归类的，否则是它根本没有分开报的。 */
export const restOf = ({ split }: ContextUsage, w: ContextWords["contextWindow"]) => split === "provider" ? [w.unsorted, w.unsortedHint] as const : [w.rest, w.restHint] as const;

/** 一条看完：各类占多少、留给回答的、还剩的，以及到哪里会自动整理。 */
export function UsageBar({ usage, lit, onLit, onSelect }: { usage: ContextUsage; lit?: string; onLit?: (id: string | undefined) => void; onSelect?: (id: string) => void }) {
  const { contextWindow: w } = useContextWords();
  const used = usedTokens(usage);
  const limit = Math.max(usage.limit ?? used, used, 1);
  const fit = fitOf(usage);
  const wide = (tokens: number): CSSProperties => ({ width: `${(tokens / limit) * 100}%` });
  return (
    <div className="du-context-usage" onPointerLeave={() => onLit?.(undefined)}>
      <div className="du-context-usage-bar">
        {sharesOf(usage, restOf(usage, w)[0]).map((share, at) => share.tokens > 0 && (
          <span key={share.id} title={`${share.label} ${compactNumber(share.tokens)}`} data-dim={(lit !== undefined && lit !== share.id) || undefined} data-pick={onSelect ? true : undefined} style={{ ...tintOf(share, at), ...wide(share.tokens * fit) }}
            onPointerEnter={() => onLit?.(share.id)} onClick={() => onSelect?.(share.id)} />
        ))}
        {usage.reserved && usage.limit ? <span className="du-context-usage-reserved" title={`${w.reserved} ${compactNumber(usage.reserved)}`} style={wide(usage.reserved)} /> : null}
      </div>
      {usage.compactAt && usage.limit && <span className="du-context-usage-line" title={w.compactAt} style={{ insetInlineStart: `${Math.min(100, (usage.compactAt / limit) * 100)}%` }} />}
    </div>
  );
}

const CELLS = 200;

export interface ContextMapProps extends RootProps {
  usage: ContextUsage;
  view?: "bar" | "grid";
  onOpenPart?: (shareId: string, partId: string) => void;
  actions?: ReactNode;
}

/** 窗口里各类内容占多少。条形看比例，方格看体量；点一类看里面的每一项。 */
export function ContextMap({ usage, view: initial = "bar", onOpenPart, actions, className, id }: ContextMapProps) {
  const { contextWindow: w, common } = useContextWords();
  const [view, setView] = useState(initial);
  const [lit, setLit] = useState<string>();
  const [inside, setInside] = useState<string>();
  const table = useId();
  const used = usedTokens(usage);
  const limit = Math.max(usage.limit ?? used, used, 1);
  const [rest, restHint] = restOf(usage, w);
  const shares = sharesOf(usage, rest);
  const read = isRead(usage);
  const share = shares.find((each) => each.id === inside);
  const state = fullnessOf(usage);

  // 每类至少占一格，小的也看得见；大的让出多出来的格子
  const cells: (ContextShare | "reserved" | undefined)[] = [];
  shares.forEach((each) => { if (each.tokens > 0) for (let n = Math.max(1, Math.round((each.tokens / limit) * CELLS)); n > 0; n--) cells.push(each); });
  const kept = usage.limit ? Math.round(((usage.reserved ?? 0) / limit) * CELLS) : 0;
  while (cells.length < CELLS - kept) cells.push(undefined);
  while (cells.length < CELLS) cells.push("reserved");
  cells.length = CELLS;

  const rows = share
    ? (share.parts ?? []).map((part) => ({ id: part.id, label: part.label, note: part.description, tokens: part.tokens, tint: tintOf(share, shares.indexOf(share)), of: share.tokens, open: onOpenPart ? () => onOpenPart(share.id, part.id) : undefined })).sort((a, b) => b.tokens - a.tokens)
    : shares.map((each, at) => ({ id: each.id, label: each.label, note: each.id === REST ? restHint : each.description, tokens: each.tokens, tint: tintOf(each, at), of: limit, open: each.parts?.length ? () => setInside(each.id) : undefined }));
  return (
    <Section id={id} className={className} title={w.mapTitle} description={w.mapHint} actions={<>{actions}<Segments label={w.view} iconOnly value={view} onChange={setView} options={[{ value: "bar", label: w.asBar, icon: "minus" }, { value: "grid", label: w.asGrid, icon: "grid" }]} /></>}>
      <div className="du-context-row du-context-wrap du-context-map-total">
        <strong className="du-context-num">{read ? compactNumber(used) : "—"}</strong>
        <span className="du-context-note">{usage.limit ? `/ ${common.tokens(compactNumber(usage.limit))}${read ? `（${percent(used, usage.limit)}）` : ""}` : common.tokens("")}</span>
        {usage.measured && <span className="du-context-faint du-context-small">{w.measured[usage.measured]}</span>}
      </div>
      {view === "bar" ? <UsageBar usage={usage} lit={lit ?? inside} onLit={setLit} onSelect={(each) => setInside(shares.find((one) => one.id === each)?.parts?.length ? each : undefined)} /> : (
        <div>
          <div className="du-context-cells" aria-hidden="true" onPointerLeave={() => setLit(undefined)}>
            {cells.map((cell, at) => <i key={at} data-kind={cell === "reserved" ? "reserved" : cell ? "used" : "free"} data-dim={(typeof cell === "object" && (lit ?? inside) !== undefined && (lit ?? inside) !== cell.id) || undefined} style={typeof cell === "object" ? tintOf(cell, shares.indexOf(cell)) : undefined} onPointerEnter={() => setLit(typeof cell === "object" ? cell.id : undefined)} />)}
          </div>
          <p className="du-context-field-hint">{w.each(common.tokens(compactNumber(limit / CELLS)))}</p>
        </div>
      )}
      {state !== "normal" && <Callout size="sm" tone={state === "full" ? "danger" : state === "tight" ? "warning" : "neutral"}>{state !== "unknown" ? w[state] : read ? w.noLimit : w.unknown}</Callout>}
      {share && <div className="du-context-row"><Button size="sm" variant="ghost" icon="arrowLeft" onClick={() => setInside(undefined)}>{w.back}</Button><span className="du-context-strong" id={table}>{share.label}</span></div>}
      <ul className="du-context-lines" aria-labelledby={share ? table : undefined}>
        {rows.map((row) => (
          <li key={row.id} className="du-context-map-row du-context-hit" data-lit={lit === row.id || undefined} onPointerEnter={() => { if (!share) setLit(row.id); }} onPointerLeave={() => setLit(undefined)}>
            <i className="du-context-dot" style={row.tint} />
            <div className="du-context-grow">
              {row.open ? <button type="button" className="du-context-cover" onClick={row.open} onFocus={() => { if (!share) setLit(row.id); }} onBlur={() => setLit(undefined)}>{row.label}</button> : row.label}
              {row.note && <p className="du-context-note">{row.note}</p>}
            </div>
            <span className="du-context-num du-context-small">{compactNumber(row.tokens)}</span>
            <span className="du-context-num du-context-faint du-context-map-part">{percent(row.tokens, row.of)}</span>
            <Icon name="chevronRight" size="sm" className={cx("du-context-faint", !row.open && "du-context-gone")} />
          </li>
        ))}
        {rows.length === 0 && <li className="du-context-note du-context-pad">{w.nothingIn}</li>}
        {!share && read && usage.limit && (
          <li className="du-context-map-row"><i className="du-context-dot du-context-dot-free" /><span className="du-context-grow du-context-faint">{w.free}</span><span className="du-context-num du-context-small">{compactNumber(Math.max(0, usage.limit - used - (usage.reserved ?? 0)))}</span><span className="du-context-num du-context-faint du-context-map-part">{percent(Math.max(0, usage.limit - used - (usage.reserved ?? 0)), limit)}</span><Icon name="chevronRight" size="sm" className="du-context-gone" /></li>
        )}
        {!share && !!usage.deferred?.length && <li className="du-context-note du-context-pad">{w.deferred} · {w.deferredHint}</li>}
        {!share && usage.deferred?.map((each) => (
          <li key={each.id} className="du-context-map-row"><i className="du-context-dot du-context-dot-later" /><span className="du-context-grow">{each.label}</span><span className="du-context-num du-context-small">{compactNumber(each.tokens)}</span><span className="du-context-map-part" /><Icon name="chevronRight" size="sm" className="du-context-gone" /></li>
        ))}
      </ul>
    </Section>
  );
}
