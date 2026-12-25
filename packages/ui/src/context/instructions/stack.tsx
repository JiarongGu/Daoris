import { useMemo, useState } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { cx } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber, estimateTokens } from "../core/text.ts";
import type { Actor, Awaitable, LoadStatus, RootProps, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Load, Meta, Section } from "../parts/basics.tsx";
import type { LayerKind } from "./words.ts";
import "../parts/parts.css";
import { Switch } from "../../forms/choice/Choice.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./instructions.css";

export interface InstructionLayer {
  id: string;
  kind: LayerKind;
  title: string;
  text: string;
  /** 文件位置。 */
  path?: string;
  /** 只管哪些文件，例如 docs/**。 */
  applies?: string;
  /** 由哪一层引用进来。 */
  parentId?: string;
  enabled?: boolean;
  /** 上级规定，不能关也不能改；写明是谁定的。 */
  locked?: string;
  tokens?: number;
  updatedAt?: TimeInput;
  by?: Actor;
  /** 这一层里被别层取代的句子。quote 要与 text 里的一段完全一致。 */
  replaced?: readonly { quote: string; byLayerId: string }[];
}

const layerIcon: Record<LayerKind, IconName> = { managed: "shieldCheck", person: "person", role: "agent", project: "folder", path: "fileCode", local: "monitor", imported: "link" };

/* 把一层切成留下的和被取代的几段。 */
function split(layer: InstructionLayer): { text: string; by?: string }[] {
  const parts: { text: string; by?: string }[] = [];
  let rest = layer.text;
  const marks = (layer.replaced ?? []).map((each) => ({ ...each, at: layer.text.indexOf(each.quote) })).filter((each) => each.at >= 0).sort((a, b) => a.at - b.at);
  let passed = 0;
  for (const mark of marks) {
    const at = mark.at - passed;
    if (at < 0) continue;
    if (at > 0) parts.push({ text: rest.slice(0, at) });
    parts.push({ text: mark.quote, by: mark.byLayerId });
    rest = rest.slice(at + mark.quote.length);
    passed = mark.at + mark.quote.length;
  }
  if (rest) parts.push({ text: rest });
  return parts;
}

export interface InstructionStackProps extends RootProps {
  /** 从最宽到最具体。顺序就是生效的次序，由宿主决定。 */
  layers: readonly InstructionLayer[];
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  onToggle?: (layer: InstructionLayer, enabled: boolean) => Awaitable;
  onEdit?: (layer: InstructionLayer) => void;
  onAdd?: () => void;
}

/** 现在生效的指令由哪几层合成，每句来自哪里，哪句被更具体的说法取代了。 */
export function InstructionStack({ layers, status = "ready", error, onRetry, onToggle, onEdit, onAdd, className, id }: InstructionStackProps) {
  const { layers: w, common } = useContextWords();
  const [merged, setMerged] = useState(false);
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set());
  const task = useTask();
  const titleOf = (layerId: string | undefined) => layers.find((each) => each.id === layerId)?.title ?? "";
  const size = (layer: InstructionLayer) => layer.tokens ?? estimateTokens(layer.text);
  const active = layers.filter((layer) => layer.enabled !== false);
  const total = useMemo(() => active.reduce((sum, layer) => sum + size(layer), 0), [active]);
  const flip = (layerId: string) => { const next = new Set(open); if (!next.delete(layerId)) next.add(layerId); setOpen(next); };
  const body = (layer: InstructionLayer) => layer.text.trim() ? (
    <div className="du-context-text du-context-layer-text">
      {split(layer).map((part, at) => part.by
        ? <s key={at} title={w.replacedBy(titleOf(part.by))}>{part.text}<span className="du-foundation-hidden">（{w.replacedBy(titleOf(part.by))}）</span></s>
        : <span key={at}>{part.text}</span>)}
    </div>
  ) : <p className="du-context-note">{w.emptyLayer}</p>;
  return (
    <Section id={id} className={className} title={w.title} description={w.hint} actions={(
      <>
        {layers.length > 0 && <Segments label={w.view} value={merged ? "merged" : "layers"} onChange={(value) => setMerged(value === "merged")} options={[{ value: "layers", label: w.byLayer }, { value: "merged", label: w.merged }]} />}
        {onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>}
      </>
    )}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <Load status={status} filled={layers.length > 0} error={error} onRetry={onRetry}>
        {layers.length === 0 ? <Empty art={<Icon name="text" size="xl" />} title={w.empty} description={w.emptyHint} /> : merged ? (
          <div className="du-context-panel du-context-merged">
            {active.filter((layer) => layer.text.trim()).map((layer) => (
              <div key={layer.id} className="du-context-merged-row">
                <button type="button" className="du-context-merged-from" disabled={!onEdit || Boolean(layer.locked)} onClick={() => onEdit?.(layer)}><Icon name={layerIcon[layer.kind]} size="sm" />{layer.title}</button>
                {body(layer)}
              </div>
            ))}
          </div>
        ) : (
          <ol className="du-context-lines">
            {layers.map((layer) => {
              const off = layer.enabled === false;
              const shown = open.has(layer.id);
              const replaced = layer.replaced?.length ?? 0;
              return (
                <li key={layer.id} className="du-context-layer" data-off={off || undefined} data-nested={layer.parentId ? true : undefined}>
                  <div className="du-context-layer-head">
                    <Icon name={layerIcon[layer.kind]} size="md" className="du-context-faint" />
                    <div className="du-context-grow">
                      <button type="button" className="du-context-layer-title" aria-expanded={shown} onClick={() => flip(layer.id)}>{layer.title}<Icon name="chevronDown" size="sm" /></button>
                      <Meta>
                        <span>{w.kinds[layer.kind]}</span>
                        {layer.applies && <span className="du-context-mono">{w.applies(layer.applies)}</span>}
                        {layer.parentId && <span>{w.importedBy(titleOf(layer.parentId))}</span>}
                        <span className="du-context-num">{common.tokens(compactNumber(size(layer)))}</span>
                        {layer.by && <ActorName actor={layer.by} mark={false} />}
                        {layer.updatedAt !== undefined && <Timestamp at={layer.updatedAt} />}
                      </Meta>
                    </div>
                    <div className="du-context-actions">
                      {replaced > 0 && !off && <Badge tone="warning">{w.replaced(replaced)}</Badge>}
                      {off && <Badge>{w.off}</Badge>}
                      {layer.locked
                        ? <Badge icon="lock" title={layer.locked}>{w.locked}</Badge>
                        : <>
                          {onEdit && <Button size="xs" variant="ghost" onClick={() => onEdit(layer)}>{w.edit}</Button>}
                          {onToggle && <Switch label={w.enable(layer.title)} checked={!off} onChange={(on) => void task.run(() => onToggle(layer, on))} />}
                        </>}
                    </div>
                  </div>
                  {shown && <div className="du-context-layer-body">{layer.locked && <p className="du-context-note">{layer.locked}</p>}{layer.path && <p className="du-context-note du-context-mono">{layer.path}</p>}{body(layer)}</div>}
                </li>
              );
            })}
          </ol>
        )}
      </Load>
      {layers.length > 0 && <p className={cx("du-context-note", "du-context-num")}>{w.total(` ${common.tokens(compactNumber(total))}`)}</p>}
    </Section>
  );
}
