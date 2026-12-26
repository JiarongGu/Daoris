import type { RootProps } from "../../foundation/utils.ts";
import { RangeInput } from "../../foundation/Input.tsx";
import { type CSSProperties } from "react";
import { Button } from "../../foundation/Button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber } from "../core/text.ts";
import type { Awaitable, Hue } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { hueStyle, Section } from "../parts/Basics.tsx";
import "../parts/parts.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Switch } from "../../forms/choice/Choice.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import "./window.css";

export interface BudgetShare {
  id: string;
  label: string;
  description?: string;
  hue?: Hue;
  min?: number;
  max?: number;
  /** 没有指定时，宿主自动分给它多少。跟着 onDraftChange 重算。 */
  auto?: number;
  /** 现在实际需要多少，用来提示不够。 */
  needed?: number;
}

/** 指定了词元数的分类；没有出现的就是自动。 */
export type BudgetPlan = Readonly<Record<string, number>>;

export interface ContextBudgetProps extends RootProps {
  total: number;
  shares: readonly BudgetShare[];
  /** 正在使用的分法。 */
  value: BudgetPlan;
  /** 调整过程中的分法。给了就由宿主保管。 */
  draft?: BudgetPlan;
  onDraftChange?: (plan: BudgetPlan) => void;
  onSave: (plan: BudgetPlan) => Awaitable;
  presets?: readonly { id: string; label: string; hint?: string; plan: BudgetPlan }[];
}

const same = (a: BudgetPlan, b: BudgetPlan) => {
  const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
  return [...keys].every((key) => a[key] === b[key]);
};

/** 上下文空间的分配。拖动就是指定，其余自动让位；哪一项会不够用，当场说出来。 */
export function ContextBudget({ total, shares, value, draft, onDraftChange, onSave, presets = [], className,  }: ContextBudgetProps) {
  const { budget: w, common } = useContextWords();
  const [plan, setPlan] = useControlled(draft, value, onDraftChange);
  const task = useTask();
  const given = new Map(shares.map((share) => [share.id, plan[share.id] ?? share.auto ?? 0]));
  const sum = [...given.values()].reduce((all, each) => all + each, 0);
  const over = sum - total;
  const step = Math.max(1, Math.round(total / 200));
  const changed = !same(plan, value);
  const set = (share: BudgetShare, tokens: number | undefined) => {
    const next: Record<string, number> = { ...plan };
    if (tokens === undefined) delete next[share.id]; else next[share.id] = Math.round(tokens);
    setPlan(next);
  };
  return (
    <Section className={className} title={w.title} description={w.hint} actions={presets.length > 0 && <MenuButton label={w.presets} variant="ghost" entries={[...presets.map((each) => ({ id: each.id, label: each.label, description: each.hint, checked: same(each.plan, plan), onSelect: () => setPlan(each.plan) })), { type: "separator" }, { id: "auto", label: w.reset, onSelect: () => setPlan({}) }]}>{w.presets}</MenuButton>}>
      <div className="du-context-usage-bar du-context-budget-bar" aria-hidden="true">
        {shares.map((share, at) => <span key={share.id} style={{ ...hueStyle(share.hue ?? (at % 8) + 1), width: `${((given.get(share.id) ?? 0) / Math.max(total, sum)) * 100}%` }} data-auto={plan[share.id] === undefined || undefined}>{(given.get(share.id) ?? 0) / total > 0.09 && share.label}</span>)}
      </div>
      <ul className="du-context-lines">
        {shares.map((share, at) => {
          const tokens = given.get(share.id) ?? 0;
          const auto = plan[share.id] === undefined;
          const lack = (share.needed ?? 0) - tokens;
          return (
            <li key={share.id} className="du-context-budget" style={hueStyle(share.hue ?? (at % 8) + 1)}>
              <div className="du-context-row">
                <i className="du-context-dot" />
                <span className="du-context-strong du-context-grow du-context-clip">{share.label}</span>
                <span className="du-context-num du-context-small">{compactNumber(tokens)}</span>
                <label className="du-context-row du-context-small du-context-faint">{w.auto}<Switch label={w.autoFor(share.label)} checked={auto} onChange={(on) => set(share, on ? undefined : tokens)} /></label>
              </div>
              <RangeInput aria-label={w.shareOf(share.label)} aria-valuetext={common.tokens(compactNumber(tokens))} min={share.min ?? 0} max={share.max ?? total} step={step} value={tokens} data-auto={auto || undefined}
                style={{ "--_at": `${((tokens - (share.min ?? 0)) / Math.max(1, (share.max ?? total) - (share.min ?? 0))) * 100}%` } as CSSProperties} onChange={(next) => set(share, next)} />
              <p className="du-context-note">
                {share.description}{share.description && share.needed !== undefined && "　"}
                {share.needed !== undefined && (lack > step ? <span className="du-context-warn">{w.short(common.tokens(compactNumber(lack)))}</span> : <span className="du-context-faint">{w.needs(compactNumber(share.needed))}</span>)}
              </p>
            </li>
          );
        })}
      </ul>
      {over > step && <Callout size="sm" tone="danger" live>{w.over(common.tokens(compactNumber(over)))}</Callout>}
      {over < -step && <p className="du-context-note du-context-num">{w.left} {common.tokens(compactNumber(-over))}</p>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions du-context-end">
        {changed && <Button size="sm" variant="ghost" onClick={() => setPlan(value)}>{common.undo}</Button>}
        <Button size="sm" variant={changed ? "solid" : "outline"} disabled={!changed} disabledReason={over > step ? w.over(common.tokens(compactNumber(over))) : undefined} action={() => task.run(() => onSave(plan))}>{changed ? w.save : w.saved}</Button>
      </div>
    </Section>
  );
}
