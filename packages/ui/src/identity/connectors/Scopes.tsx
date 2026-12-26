// 授权范围。选什么、为什么、比上次多了什么，都写成人看得懂的话。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useId } from "react";
import { groupBy } from "../core/group.ts";
import { addScopes, compareScopes, dropScopes, neededBy, presetOf, settleScopes } from "../core/scopes.ts";
import type { AccessScope, ScopePreset, ScopeRisk } from "../core/types.ts";
import type { IconName } from "../parts/shared.ts";
import { useAccessWords } from "../settings.tsx";
import { gap } from "../parts/bits.tsx";
import { Badge, Checkbox, Icon, Segmented } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/connectors.css";

export const riskLook: Record<ScopeRisk, { icon: IconName; tone: "neutral" | "warning" | "danger" }> = {
  read: { icon: "eye", tone: "neutral" }, write: { icon: "edit", tone: "warning" }, admin: { icon: "alert", tone: "danger" },
};

export interface ScopePickerProps extends RootProps {
  scopes: readonly AccessScope[];
  value: readonly string[];
  onChange?: (value: string[]) => void;
  /** 之前已经同意的。给了就标出这次新增和收回的。 */
  granted?: readonly string[];
  presets?: readonly ScopePreset[];
  disabled?: boolean;
  label?: string;
}

/** 选授权范围。选一项会带上它依赖的，去掉一项会带走依赖它的；必需的锁着。 */
export function ScopePicker({ scopes, value, onChange, granted, presets, disabled, label, className, style, ref }: ScopePickerProps) {
  const w = useAccessWords().scopes, base = useId(), now = settleScopes(scopes, value), fixed = disabled || !onChange;
  const change = granted && compareScopes(granted, now), preset = presets && presetOf(presets, scopes, now);
  const groups = groupBy(scopes, (scope) => scope.group ?? "");
  const name = (id: string) => scopes.find((scope) => scope.id === id)?.title ?? id;
  return (
    <div style={style} ref={ref} className={cx("du-identity-scopes", className)} role="group" aria-label={label ?? w.title}>
      {presets && !fixed && <Segmented size="sm" aria-label={w.presets} value={preset?.id ?? "own"} options={[...presets.map((one) => ({ value: one.id, label: one.title })), { value: "own", label: w.own, disabled: !!preset }]}
        onChange={(id: string) => { const next = presets.find((one) => one.id === id); if (next) onChange(settleScopes(scopes, addScopes(scopes, [], next.scopes))); }} />}
      {groups.map(([group, list]) => {
        const open = list.filter((scope) => !scope.required && !scope.unavailable), on = open.filter((scope) => now.includes(scope.id)).length;
        return (
          <section key={group} aria-labelledby={group ? `${base}-${group}` : undefined}>
            {group && (
              <header>
                <h4 id={`${base}-${group}`}>{group}</h4>
                {!fixed && open.length > 1 && <Checkbox size="sm" aria-label={w.allOf(group)} label={w.all} checked={on === open.length} mixed={on > 0 && on < open.length}
                  onChange={() => onChange((on === open.length ? dropScopes : addScopes)(scopes, now, open.map((scope) => scope.id)))} />}
              </header>
            )}
            <ul>
              {list.map((scope) => {
                const { id, risk = "read" } = scope, picked = now.includes(id), users = picked ? neededBy(scopes, now, id) : [], look = riskLook[risk];
                const marks = change?.added.includes(id) ? "added" : change?.removed.includes(id) ? "removed" : undefined;
                return (
                  <li key={id} data-picked={picked || undefined} data-change={marks}>
                    <Checkbox checked={picked} disabled={fixed || scope.required || !!scope.unavailable} onChange={(next: boolean) => onChange?.((next ? addScopes : dropScopes)(scopes, now, [id]))}
                      label={<span className="du-identity-scope-name">{scope.title}
                        {risk !== "read" && <Badge size="sm" tone={look.tone} icon={look.icon}>{w.risks[risk]}</Badge>}
                        {scope.required && <Badge size="sm" icon="lock">{w.required}</Badge>}
                        {marks && <Badge size="sm" variant="outline" tone={marks === "added" ? "accent" : "neutral"}>{w[marks]}</Badge>}
                      </span>}
                      description={[scope.unavailable ?? scope.description, users.length > 0 && !scope.required && !fixed && w.neededBy(users.map((one) => one.title)), !picked && !!scope.requires?.length && w.brings(scope.requires.map(name))].filter((part): part is string => !!part).reduce((all, part) => (all ? all + gap(all) + part : part), "") || undefined} />
                  </li>
                );
              })}
            </ul>
          </section>
        );
      })}
    </div>
  );
}

/** 一行话说清给了什么，用在收起的卡片里。 */
export function ScopeSummary({ scopes, value, className, style, ref }: { scopes: readonly AccessScope[]; value: readonly string[] } & RootProps<HTMLSpanElement>) {
  const w = useAccessWords().scopes, picked = scopes.filter((scope) => value.includes(scope.id));
  return (
    <span style={style} ref={ref} className={cx("du-identity-scope-summary", className)}>
      {(["read", "write", "admin"] as const).map((risk) => {
        const count = picked.filter((scope) => (scope.risk ?? "read") === risk).length;
        return count > 0 && <span key={risk} data-risk={risk}><Icon name={riskLook[risk].icon} size="sm" />{w.counts[risk](count)}</span>;
      })}
      {picked.length === 0 && w.nothing}
    </span>
  );
}
