import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import type { AccessScope, ConnectorTool, ToolRule } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { ManagedMark } from "../parts/Bits.tsx";
import { Empty, SearchField, Segmented } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/connectors.css";

const rules: readonly ToolRule[] = ["allow", "ask", "deny"];

export interface ToolAccessProps extends RootProps {
  tools: readonly ConnectorTool[];
  value: Readonly<Record<string, ToolRule>>;
  onChange?: (value: Record<string, ToolRule>) => void;
  /** 没写的按什么算。默认只看的直接用，会改东西的先问。 */
  fallback?: (tool: ConnectorTool) => ToolRule;
  /** 现在有的授权。缺授权的工具标出来，规则照样能先定好。 */
  granted?: readonly string[];
  scopes?: readonly AccessScope[];
}

export const usualRule = (tool: ConnectorTool): ToolRule => (tool.effect === "write" ? "ask" : "allow");

/** 每个工具直接用、先问、还是不许用。可以整组一起改。 */
export function ToolAccess({ tools, value, onChange, fallback = usualRule, granted, scopes = [], className, style, ref }: ToolAccessProps) {
  const w = useAccessWords().tools, [query, setQuery] = useState(""), text = query.trim().toLocaleLowerCase();
  const ruleOf = (tool: ConnectorTool) => value[tool.id] ?? fallback(tool);
  const shown = tools.filter((tool) => !text || `${tool.name} ${tool.description ?? ""}`.toLocaleLowerCase().includes(text));
  const options = rules.map((rule) => ({ value: rule, label: w[rule] }));
  return (
    <div style={style} ref={ref} className={cx("du-identity-tools", className)}>
      {tools.length > 8 && <SearchField label={w.search} value={query} onChange={setQuery} />}
      {shown.length === 0 && <Empty layout="line" title={w.none} />}
      {(["read", "write"] as const).map((effect) => {
        const list = shown.filter((tool) => (tool.effect ?? "read") === effect), free = list.filter((tool) => !tool.managed), found = new Set(free.map(ruleOf));
        return list.length > 0 && (
          <section key={effect} aria-label={w[effect]}>
            <header>
              <h4>{w[effect]}<small>{list.length}</small></h4>
              {/* 各不相同时哪一段都不亮，按一下就都改成它 */}
              {onChange && free.length > 1 && <Segmented size="sm" aria-label={w.allOf(w[effect])} value={(found.size === 1 ? [...found][0]! : "") as ToolRule} options={options}
                onChange={(rule: ToolRule) => onChange({ ...value, ...Object.fromEntries(free.map((tool) => [tool.id, rule])) })} />}
            </header>
            <ul>
              {list.map((tool) => {
                const lack = granted && tool.scopes?.filter((id) => !granted.includes(id));
                return (
                  <li key={tool.id}>
                    <div><span>{tool.name}</span>{tool.description && <small>{tool.description}</small>}{!!lack?.length && <small data-tone="warning">{w.lacks(lack.map((id) => scopes.find((scope) => scope.id === id)?.title ?? id))}</small>}</div>
                    {tool.managed && <ManagedMark managed={tool.managed} />}
                    <Segmented size="sm" aria-label={w.ruleOf(tool.name)} value={ruleOf(tool)} options={options} disabled={!onChange || !!tool.managed} onChange={(rule: ToolRule) => onChange?.({ ...value, [tool.id]: rule })} />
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
