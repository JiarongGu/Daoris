import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { useId, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { versionNumber } from "../../files/VersionHistory.tsx";
import { useFileWords } from "../../files/words.ts";
import { cx, Icon, IconButton, useControlled } from "../core/foundation.ts";
import type { ArtifactVersion } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { Segments, type SegmentOption } from "../../foundation/Segments.tsx";
import { NativeSelect } from "../../foundation/Input.tsx";
import "./compare.css";

/** changes 逐行改动   side 并排   swipe 叠在一起，拖中线揭开 */
export type CompareLayout = "changes" | "side" | "swipe";

export interface CompareViewProps extends RootProps<HTMLElement> {
  versions: readonly ArtifactVersion[];
  from: string;
  to: string;
  onChange: (from: string, to: string) => void;
  /** 画出某一版的样子。给了它才有并排和叠看。 */
  renderVersion?: ((version: ArtifactVersion) => ReactNode) | undefined;
  /** 画出逐行改动，交给开发目录的差异组件或应用自己的。 */
  renderChanges?: ((from: ArtifactVersion, to: ArtifactVersion) => ReactNode) | undefined;
  layout?: CompareLayout | undefined;
  defaultLayout?: CompareLayout | undefined;
  onLayoutChange?: ((layout: CompareLayout) => void) | undefined;
  stats?: { added: number; removed: number } | undefined;
  onClose?: (() => void) | undefined;
}

/** 比较两个版本。画什么由应用给，这里负责选哪两版、怎么摆。 */
export function CompareView({ versions, from, to, onChange, renderVersion, renderChanges, layout, defaultLayout, onLayoutChange, stats, onClose, className, style, ref }: CompareViewProps) {
  const t = useArtifactWords(), v = useFileWords();
  const [chosen, setLayout] = useControlled<CompareLayout>(layout, defaultLayout ?? (renderChanges ? "changes" : "side"), onLayoutChange);
  const older = versions.find((version) => version.id === from);
  const newer = versions.find((version) => version.id === to);
  const options = [...versions].reverse().map((version) => ({ value: version.id, label: [v.version.number(versionNumber(versions, version)), version.name].filter(Boolean).join(" · ") }));
  const layouts: SegmentOption<CompareLayout>[] = [
    ...(renderChanges ? [{ value: "changes" as const, label: t.compare.changes, icon: "diff" as const }] : []),
    ...(renderVersion ? [{ value: "side" as const, label: t.compare.side, icon: "panelRight" as const }, { value: "swipe" as const, label: t.compare.swipe, icon: "layers" as const }] : []),
  ];
  const current = layouts.some((option) => option.value === chosen) ? chosen : layouts[0]?.value;

  return (
    <section style={style} ref={ref} aria-label={t.compare.title} className={cx("du-artifacts-compare", className)}>
      <header>
        <div className="du-artifacts-compare-pick">
          <NativeSelect size="sm" label={t.compare.from} value={from} options={options} onChange={(id) => onChange(id, to)} />
          <IconButton icon="arrowRight" label={t.compare.swap} size="xs" onClick={() => onChange(to, from)} />
          <NativeSelect size="sm" label={t.compare.to} value={to} options={options} onChange={(id) => onChange(from, id)} />
        </div>
        {stats && <ChangeCount {...stats} />}
        <span className="du-artifacts-compare-gap" />
        {layouts.length > 1 && current && <Segments size="sm" label={t.compare.layout} iconOnly value={current} options={layouts} onChange={setLayout} />}
        {onClose && <IconButton icon="close" label={t.compare.close} size="sm" onClick={onClose} />}
      </header>
      {!older || !newer || from === to
        ? <p className="du-artifacts-compare-same">{t.compare.same}</p>
        : current === "changes" ? <div className="du-artifacts-compare-body">{renderChanges?.(older, newer)}</div>
          : current === "swipe" ? <Swipe before={renderVersion?.(older)} after={renderVersion?.(newer)} beforeLabel={v.version.number(versionNumber(versions, older))} afterLabel={v.version.number(versionNumber(versions, newer))} />
            : (
              <div className="du-artifacts-compare-side">
                {[older, newer].map((version) => (
                  <figure key={version.id}><figcaption>{v.version.number(versionNumber(versions, version))}</figcaption><div>{renderVersion?.(version)}</div></figure>
                ))}
              </div>
            )}
    </section>
  );
}

function Swipe({ before, after, beforeLabel, afterLabel }: { before: ReactNode; after: ReactNode; beforeLabel: string; afterLabel: string }) {
  const t = useArtifactWords(), v = useFileWords();
  const box = useRef<HTMLDivElement>(null);
  const [part, setPart] = useState(50);
  const [dragging, setDragging] = useState(false);
  const id = useId();
  const keep = (value: number) => setPart(Math.max(0, Math.min(100, value)));
  const follow = (event: PointerEvent) => {
    const rect = box.current?.getBoundingClientRect();
    if (rect && rect.width > 0) keep(((event.clientX - rect.left) / rect.width) * 100);
  };
  const stop = () => setDragging(false);
  return (
    <div ref={box} id={id} className="du-artifacts-swipe" data-dragging={dragging || undefined} style={{ "--_part": `${part}%` } as CSSProperties}>
      <div className="du-artifacts-swipe-layer">{after}</div>
      <div className="du-artifacts-swipe-layer du-artifacts-swipe-top">{before}</div>
      <span className="du-artifacts-swipe-label" data-side="before" data-away={part < 14 || undefined}>{beforeLabel}</span>
      <span className="du-artifacts-swipe-label" data-side="after" data-away={part > 86 || undefined}>{afterLabel}</span>
      <div role="slider" tabIndex={0} aria-label={t.compare.divider} aria-controls={id} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(part)} className="du-artifacts-swipe-handle"
        onPointerDown={(event) => { if (event.button !== 0) return; event.preventDefault(); event.currentTarget.setPointerCapture(event.pointerId); event.currentTarget.focus(); setDragging(true); }}
        onPointerMove={(event) => { if (dragging) follow(event); }} onPointerUp={stop} onPointerCancel={stop} onLostPointerCapture={stop} onDoubleClick={() => keep(50)}
        onKeyDown={(event: KeyboardEvent) => {
          const step = event.shiftKey ? 10 : 2;
          if (event.key === "ArrowLeft") keep(part - step);
          else if (event.key === "ArrowRight") keep(part + step);
          else if (event.key === "Home") keep(0);
          else if (event.key === "End") keep(100);
          else return;
          event.preventDefault();
        }}><span><Icon name="chevronLeft" size="sm" /><Icon name="chevronRight" size="sm" /></span></div>
    </div>
  );
}
