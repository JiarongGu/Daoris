/* 上下文用了多少。平时是一个小圆环，按开看里面是什么。没有读数就画虚线，不画成零。 */
import type { CSSProperties } from "react";
import { Button } from "../../foundation/button.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { PickerChip } from "../parts/chip.tsx";
import type { ContextUse, Handled } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/context.css";

export interface ContextRingProps { use: ContextUse; size?: number }

export function ContextRing({ use, size = 17 }: ContextRingProps) {
  const share = use.used === undefined ? undefined : Math.min(1, use.used / Math.max(1, use.limit));
  const tone = share === undefined ? "unknown" : share >= 0.95 ? "danger" : share >= Math.min(0.8, use.compactsAt ?? 1) ? "warning" : "neutral";
  if (use.compacting) return <Spinner size={size} />;
  return (
    <svg className="du-prompt-context-ring" data-tone={tone} viewBox="0 0 20 20" width={size} height={size} aria-hidden="true">
      <circle cx="10" cy="10" r="7.6" />
      {share !== undefined && share > 0 && <circle cx="10" cy="10" r="7.6" pathLength="100" strokeDasharray={`${Math.max(2, share * 100)} 100`} />}
    </svg>
  );
}

export interface ContextBreakdownProps { use: ContextUse; onCompact?: (() => Handled) | undefined }

export function ContextBreakdown({ use, onCompact }: ContextBreakdownProps) {
  const words = usePromptWords();
  const { used, limit, parts = [], compactsAt, compacting } = use;
  const share = used === undefined ? undefined : used / Math.max(1, limit);
  const known = parts.reduce((sum, part) => sum + part.tokens, 0);
  // 几部分加起来可能比总数大，那时按加起来的画，不让条子溢出去。
  const whole = Math.max(limit, known);
  return (
    <div className="du-prompt-context">
      <div className="du-prompt-context-head">
        <b>{used === undefined ? words.context.unknown : words.context.used(words.amount(used), words.tokens(limit))}</b>
        {share !== undefined && <span>{share >= 1 ? words.context.full : share >= 0.8 ? words.context.near : words.percent(share)}</span>}
      </div>
      {used !== undefined && (
        <div className="du-prompt-context-bar" aria-hidden="true">
          {parts.length ? parts.map((part, i) => <i key={part.id} style={{ width: `${(part.tokens / whole) * 100}%`, "--_hue": `var(--du-hue-${part.hue ?? ((i % 8) + 1)})` } as CSSProperties} />) : <i style={{ width: `${Math.min(100, share! * 100)}%` }} />}
          {compactsAt !== undefined && compactsAt < 1 && <span style={{ insetInlineStart: `${compactsAt * 100}%` }} />}
        </div>
      )}
      {parts.length > 0 && (
        <dl className="du-prompt-context-parts">
          {parts.map((part, i) => <div key={part.id} style={{ "--_hue": `var(--du-hue-${part.hue ?? ((i % 8) + 1)})` } as CSSProperties}><dt>{part.label}</dt><dd>{words.amount(part.tokens)}</dd></div>)}
          {used !== undefined && used < limit && <div data-free=""><dt>{words.context.free}</dt><dd>{words.amount(limit - used)}</dd></div>}
        </dl>
      )}
      {(onCompact || compactsAt !== undefined) && (
        <div className="du-prompt-context-foot">
          <span>{compactsAt === undefined ? "" : words.context.compactsAt(words.percent(compactsAt))}</span>
          {onCompact && <Button size="sm" busy={!!compacting} busyLabel={words.context.compacting} disabled={!used} action={() => onCompact()}>{words.context.compact}</Button>}
        </div>
      )}
    </div>
  );
}

export interface ContextMeterProps extends ContextBreakdownProps {
  /** 只在用到这个比例以后才出现，默认一直在。 */
  from?: number;
}

export function ContextMeter({ use, onCompact, from = 0 }: ContextMeterProps) {
  const words = usePromptWords();
  const share = use.used === undefined ? undefined : use.used / Math.max(1, use.limit);
  if (from > 0 && !use.compacting && (share === undefined || share < from)) return null;
  const text = use.compacting ? words.context.compacting : share === undefined ? words.context.unknown : words.percent(share);
  return (
    <PickerChip bare icon={<ContextRing use={use} />} title={words.context.title} width={300} align="end" arrow={false} aria-label={`${words.context.title}：${text}`} hint={`${words.context.title} ${text}`}
      panel={() => <div className="du-prompt-panel-section"><ContextBreakdown use={use} onCompact={onCompact} /></div>} />
  );
}
