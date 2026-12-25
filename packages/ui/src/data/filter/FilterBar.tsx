import { useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import { SearchBox } from "../core/controls.tsx";
import { Float, MenuItems } from "../core/float.tsx";
import { useDataWords } from "../core/words.tsx";
import { describeRule, newRule, type FacetValue, type FilterField, type FilterKind, type FilterRule } from "./model.ts";
import { RuleEditor } from "./RuleEditor.tsx";
import "../styles/base.css";
import "../styles/filter.css";

export interface FilterBarProps<Row> {
  fields: readonly FilterField<Row>[];
  rules: readonly FilterRule[];
  onRulesChange: (rules: FilterRule[]) => void;
  /** 不给就没有搜索框。 */
  query?: string;
  onQueryChange?: (query: string) => void;
  placeholder?: string;
  /** useFilters 的 facet，选项旁显示各有多少条。 */
  facet?: (field: string) => FacetValue[];
  count?: number;
  total?: number;
  children?: ReactNode;
  className?: string;
}

const kindIcons: Record<FilterKind, IconSource> = { text: "text", number: "hash", choice: "checklist", date: "calendar", flag: "flag" };
const noFacet = () => [];

/** 一排筛选：搜索、已有的条件、添加、清除、剩多少条。每个条件点开就能改，Delete 移除。 */
export function FilterBar<Row>({ fields, rules, onRulesChange, query, onQueryChange, placeholder, facet = noFacet, count, total, children, className }: FilterBarProps<Row>) {
  const w = useDataWords();
  const bar = useRef<HTMLDivElement>(null);
  const adder = useRef<HTMLSpanElement>(null);
  const [adding, setAdding] = useState<Element | null>(null);
  const [open, setOpen] = useState<{ id: string; anchor: Element } | null>(null);

  const remove = (id: string) => {
    const at = rules.findIndex((rule) => rule.id === id);
    onRulesChange(rules.filter((rule) => rule.id !== id));
    setOpen(null);
    // 焦点落到相邻的条件，没有了就回到“添加”。
    requestAnimationFrame(() => {
      const chips = bar.current?.querySelectorAll<HTMLElement>(".du-data-chip-main");
      (chips?.[Math.min(at, chips.length - 1)] ?? adder.current?.querySelector("button"))?.focus();
    });
  };
  const close = () => {
    // 打开又没填的条件，关上时自己消失。
    const rule = rules.find((item) => item.id === open?.id);
    if (rule && rule.op !== "empty" && rule.op !== "filled" && (rule.value === null || rule.value === "" || (Array.isArray(rule.value) && rule.value.every((value) => value === null)))) onRulesChange(rules.filter((item) => item !== rule));
    setOpen(null);
  };
  const add = (field: FilterField<Row>) => {
    const rule = newRule(field);
    onRulesChange([...rules, rule]);
    setAdding(null);
    requestAnimationFrame(() => {
      const anchor = bar.current?.querySelector(`[data-rule="${rule.id}"]`);
      if (anchor) setOpen({ id: rule.id, anchor });
    });
  };
  const roam = (event: KeyboardEvent<HTMLElement>, id: string) => {
    if (event.key === "Delete" || event.key === "Backspace") { event.preventDefault(); remove(id); return; }
    const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
    if (!step) return;
    event.preventDefault();
    const stops = [...bar.current?.querySelectorAll<HTMLElement>(".du-data-chip-main, .du-data-filter-add button") ?? []];
    stops[stops.indexOf(event.currentTarget) + step]?.focus();
  };

  return <div ref={bar} className={cx("du-data-filter", className)} role="search" aria-label={w.filters}>
    {onQueryChange && <SearchBox value={query ?? ""} onChange={onQueryChange} placeholder={placeholder} onKeyDown={(event) => {
      if (event.key === "Backspace" && !event.currentTarget.value && rules.length && !isComposing(event)) { event.preventDefault(); bar.current?.querySelectorAll<HTMLElement>(".du-data-chip-main")[rules.length - 1]?.focus(); }
    }} />}
    {rules.map((rule) => {
      const field = fields.find((item) => item.key === rule.field);
      const said = describeRule(rule, field as FilterField<never> | undefined, w, facet(rule.field));
      return <span key={rule.id} className="du-data-chip" data-rule={rule.id} data-open={open?.id === rule.id || undefined}>
        <button type="button" className="du-data-chip-main" aria-haspopup="dialog" aria-expanded={open?.id === rule.id} aria-label={w.editFilter(`${said.name} ${said.text}`)}
          onKeyDown={(event) => roam(event, rule.id)} onClick={(event) => { if (open?.id === rule.id) close(); else setOpen({ id: rule.id, anchor: event.currentTarget.parentElement! }); }}>
          <span>{said.name}</span><strong>{said.text}</strong>
        </button>
        <button type="button" className="du-data-chip-remove" tabIndex={-1} aria-label={w.removeFilter(said.name)} onClick={() => remove(rule.id)}><Icon name="close" size="xs" /></button>
        {open?.id === rule.id && field && <Float anchor={open.anchor} onClose={close} label={w.editFilter(said.name)} width={260} focus=".du-data-choices input, .du-data-search input, .du-data-input, .du-data-quick button">
          <RuleEditor field={field} rule={rule} facet={facet(field.key)} onChange={(next) => onRulesChange(rules.map((item) => item.id === next.id ? next : item))} />
        </Float>}
      </span>;
    })}
    <span ref={adder} className="du-data-filter-add">
      <Button size="sm" variant="ghost" icon="filter" aria-label={w.addFilter} aria-haspopup="menu" aria-expanded={adding !== null} onClick={(event) => setAdding(adding ? null : event.currentTarget)}>{rules.length ? undefined : w.addFilter}</Button>
      {adding && <Float anchor={adding} onClose={() => setAdding(null)} role="menu" label={w.filterBy} className="du-data-float-menu">
        <MenuItems onDone={() => setAdding(null)} entries={fields.map((field) => ({ key: field.key, label: field.label, icon: field.icon ?? kindIcons[field.kind], onSelect: () => add(field) }))} />
      </Float>}
    </span>
    {(rules.length > 0 || query) && <Button size="xs" variant="ghost" onClick={() => { onRulesChange([]); onQueryChange?.(""); }}>{w.clear}</Button>}
    <span className="du-data-filter-end">
      {count !== undefined && <span className="du-data-filter-count" role="status">{total !== undefined && total !== count ? w.rowsOf(count, total) : w.rows(count)}</span>}
      {children}
    </span>
  </div>;
}

export interface SavedView<State> { id: string; name: string; state: State; icon?: IconSource; /** 自带的视图不能改名和删除。 */ fixed?: boolean; count?: number }

export interface ViewTabsProps<State> {
  views: readonly SavedView<State>[];
  current: string;
  onSelect: (view: SavedView<State>) => void;
  /** 当前内容和视图存下的不一样了。 */
  changed?: boolean;
  onSave?: (name: string) => void;
  onUpdate?: (id: string) => void;
  onRename?: (id: string, name: string) => void;
  onDelete?: (id: string) => void;
  className?: string;
}

/** 具名视图：把一组筛选、排序、列存下来，一点就回来。 */
export function ViewTabs<State>({ views, current, onSelect, changed, onSave, onUpdate, onRename, onDelete, className }: ViewTabsProps<State>) {
  const w = useDataWords();
  const [menu, setMenu] = useState<Element | null>(null);
  const [naming, setNaming] = useState<{ anchor: Element; id?: string } | null>(null);
  const [name, setName] = useState("");
  const now = views.find((view) => view.id === current);
  const ask = (anchor: Element, id?: string) => { setName(id ? now?.name ?? "" : ""); setNaming({ anchor, ...(id !== undefined && { id }) }); };
  const save = () => { const text = name.trim(); if (!text) return; if (naming?.id) onRename?.(naming.id, text); else onSave?.(text); setNaming(null); };
  return <div className={cx("du-data-views", className)}>
    <div className="du-data-views-list" role="group" aria-label={w.views}>{views.map((view) => <button key={view.id} type="button" aria-pressed={view.id === current} onClick={() => onSelect(view)}
      onKeyDown={(event) => { const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0; const to = step && (step > 0 ? event.currentTarget.nextElementSibling : event.currentTarget.previousElementSibling); if (to) (to as HTMLElement).focus(); }}>
      {renderIcon(view.icon, "sm")}{view.name}{view.count !== undefined && <small>{view.count}</small>}{view.id === current && changed && <i className="du-data-changed" title={w.changed} />}
    </button>)}</div>
    {onSave && changed && <Button size="xs" variant="ghost" icon="bookmark" onClick={(event) => ask(event.currentTarget)}>{w.saveView}</Button>}
    {now && !now.fixed && (onUpdate || onRename || onDelete) && <IconButton size="xs" icon="more" label={w.more} aria-haspopup="menu" aria-expanded={menu !== null} onClick={(event) => setMenu(menu ? null : event.currentTarget)} />}
    {menu && now && <Float anchor={menu} onClose={() => setMenu(null)} role="menu" label={w.views} className="du-data-float-menu"><MenuItems onDone={() => setMenu(null)} entries={[
      ...(onUpdate ? [{ key: "update", label: w.updateView, icon: "check" as const, disabled: !changed, onSelect: () => onUpdate(now.id) }] : []),
      ...(onRename ? [{ key: "rename", label: w.renameView, icon: "edit" as const, onSelect: () => ask(menu, now.id) }] : []),
      ...(onDelete ? [{ key: "delete", label: w.deleteView, icon: "trash" as const, danger: true, apart: true, onSelect: () => onDelete(now.id) }] : []),
    ]} /></Float>}
    {naming && <Float anchor={naming.anchor} onClose={() => setNaming(null)} label={naming.id ? w.renameView : w.saveView} width={248}>
      <form className="du-data-naming" onSubmit={(event) => { event.preventDefault(); save(); }}>
        <input className="du-data-input" value={name} placeholder={w.viewName} aria-label={w.viewName} maxLength={40} onChange={(event) => setName(event.currentTarget.value)} />
        <Button size="sm" variant="solid" type="submit" disabled={!name.trim()}>{w.save}</Button>
      </form>
    </Float>}
  </div>;
}
