/*
  模型目录。几个还是几百个都是这一张：上面搜，左边按厂商看，中间是名单，右边是眼下这一个能调的。
  点一行和上下键是同一件事，都是“看中它”；回车、双击或下面的按钮才算定下来。返回、取消都不改原来的选择。
  窄的时候厂商横着排，能调的另起一页，那一页有返回。
*/
import { Badge } from "../../foundation/status.tsx";
import { memo, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Avatar } from "../../foundation/avatar.tsx";
import { Button, TextButton } from "../../foundation/button.tsx";
import { isTyping, stride } from "../../foundation/focus.ts";
import { useLatest, useRoving } from "../../foundation/hooks.ts";
import { Icon, renderIcon } from "../../foundation/icon.tsx";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { isComposing } from "../../foundation/utils.ts";
import { Dialog, DialogClose } from "../../navigation/overlay/Dialog.tsx";
import { Marked, useVisibleRow } from "../core/options.tsx";
import type { AccountOption, EffortOption, Handled, ModelMaker, ModelOption, RunChoice, TierOption } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { AccountOptions, accountSummary } from "./AccountPicker.tsx";
import { arrange, levelIn, makersOf, type CatalogueRow, type CatalogueSection } from "./catalogue.ts";
import { EffortControl, effortName } from "./EffortPicker.tsx";
import { accountsOf, effortsOf, fitRun, modelOn, varies } from "./run.ts";
import "../styles/menu.css";
import "../styles/pickers.css";
import { Segments } from "../../foundation/segments.tsx";
import "../styles/catalogue.css";

/** 下沿的一句。`warning` 是选了可能不成。 */
export interface CatalogueNote { text: ReactNode; tone?: "warning" | undefined }

export interface ModelCatalogueProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  models: readonly ModelOption[];
  /** 厂商的次序、标志，以及没有模型时为什么。不写就从模型里认。 */
  makers?: readonly ModelMaker[] | undefined;
  /** 最近用过的几个，近的在前。名单长的时候放在最上面。 */
  recent?: readonly string[] | undefined;
  /** 正在用的。名单里标着“正在用”的是它。 */
  value: RunChoice;
  /** 已经选定、还没换上的。给了就从它打开，这时再选回正在用的，也会叫 `onChange`。 */
  wanted?: RunChoice | undefined;
  /** 定下来才叫一次。换模型时力度与账号已经按新模型理顺。 */
  onChange: (choice: RunChoice) => void;
  /** 给了就能照着写名单里没有的名字。归哪一家由 `ModelMaker.named` 决定。choice 里是一起定下的强度和账号。 */
  onName?: ((name: string, maker: string | undefined, choice: RunChoice) => void) | undefined;
  /** 各档的名字和说明，从轻到重。给了才能调，空的也算：各档照模型报告的名字显示。 */
  efforts?: readonly EffortOption[] | undefined;
  tiers?: readonly TierOption[] | undefined;
  accounts?: readonly AccountOption[] | undefined;
  onSignIn?: ((account: string) => Handled) | undefined;
  onRefreshAccount?: ((account: string) => Handled) | undefined;
  onManageAccounts?: (() => void) | undefined;
  /** 能调的那一栏最下面再放点什么，例如预算。 */
  end?: ReactNode;
  /** 对话框的名字。不写是“选择模型”；几位都在时写明是谁的。 */
  title?: string | undefined;
  /** 下沿的一句：什么时候换上，或者还在读账号。给函数就按看中的这一个来说，例如换成它会怎样。 */
  note?: ReactNode | ((choice: RunChoice) => CatalogueNote | undefined);
  /** 打开时搜索框里已经有的字。 */
  start?: string | undefined;
  /** 关上以后焦点去哪。空着就回到打开它的地方。 */
  returnFocus?: RefObject<HTMLElement | null> | undefined;
}

export function ModelCatalogue(props: ModelCatalogueProps) {
  // 每次打开都从现在的选择重新开始；收起时留着，等它退完场。
  const [round, setRound] = useState(0), [was, setWas] = useState(props.open);
  if (was !== props.open) {
    setWas(props.open);
    if (props.open) setRound(round + 1);
  }
  return <Catalogue key={round} {...props} />;
}

const none: readonly never[] = [];
const rich = ({ description, context, maxContext, accepts, features, cost }: ModelOption) => !!(description || context || maxContext || accepts || features?.length || cost);
/** 厂家自己的写法。 */
const codeOf = ({ code, id }: ModelOption) => code ?? id;
const same = (a: RunChoice, b: RunChoice) => a.model === b.model && a.effort === b.effort && (a.account ?? null) === (b.account ?? null) && a.tier === b.tier;

const Mark = ({ maker, makers, size }: { maker: string; makers: readonly ModelMaker[]; size: "xs" | "sm" }) => {
  const icon = makers.find(({ name }) => name === maker)?.icon;
  return <span className="du-prompt-model-mark">{icon ? renderIcon(icon, size) : <Avatar name={maker} size={size} shape="square" decorative />}</span>;
};

function Catalogue({
  open, onOpenChange, models, makers: given, recent, value, wanted, onChange, onName, efforts: levels, tiers = none, accounts = none, onSignIn, onRefreshAccount, onManageAccounts, end, title, note, start = "", returnFocus,
}: ModelCatalogueProps) {
  const words = usePromptWords(), id = useId(), chosen = wanted ?? value;
  const search = useRef<HTMLInputElement>(null), list = useRef<HTMLDivElement>(null), side = useRef<HTMLDivElement>(null);
  const [query, setQuery] = useState(start), [maker, setMaker] = useState<string>();
  const [picked, setPicked] = useState<CatalogueRow | undefined>(() => { const model = models.find(item => item.id === chosen.model); return model && { key: "", model }; });
  const [aimed, setAimed] = useState<{ query: string; key: string }>();
  // 要的力度和账号一直记着：看过一个调不了的模型，再看别的，还是原来要的那一档。各家记各家的，看别家时从那一家的默认开始。
  const [wishes, setWishes] = useState<Readonly<Record<string, Pick<RunChoice, "effort" | "account">>>>(() => ({ [models.find(item => item.id === chosen.model)?.maker ?? ""]: chosen }));
  const [pace, setPace] = useState(chosen.tier), [stepped, setStepped] = useState(false);
  const [page, setPage] = useState<"models" | "setup" | "accounts">("models");

  const typed = query.trim(), makers = useMemo(() => makersOf(models, given), [models, given]), efforts = levels ?? none;
  // 名字后面跟着一档强度时，按名字找，强度照写的；自己动手调过，就听手的。
  const [byHand, setByHand] = useState<string>(), spelt = useMemo(() => levels && levelIn(models, levels, typed), [models, levels, typed]), written = byHand === typed ? undefined : spelt?.level;
  const { sections, counts, total } = useMemo(() => arrange({ models, makers, recent, query: spelt?.query ?? typed, maker, own: !!onName }), [models, makers, recent, spelt?.query ?? typed, maker, !!onName]);
  const rows = useMemo(() => sections.flatMap(section => section.rows), [sections]);
  const twice = useMemo(() => {
    const seen = new Set<string>(), again = new Set<string>();
    for (const { maker, name } of models) { const key = `${maker}\u0000${name}`; if (seen.has(key)) again.add(key); seen.add(key); }
    return again;
  }, [models]);

  // 搜索时最前面的一个就是眼下这个，直到自己挪开。没在搜，看中的一直是它，哪怕正翻着别家。
  const held = picked?.model ? models.find(({ id }) => id === picked.model!.id) : undefined;
  let at = -1;
  if (typed) at = Math.max(rows.length ? 0 : -1, aimed?.query === typed ? rows.findIndex(({ key }) => key === aimed.key) : -1);
  else if (picked) {
    at = rows.findIndex(({ key }) => key === picked.key);
    if (at < 0 && held) at = rows.findIndex(({ model }) => model?.id === held.id);
  }
  const current = rows[at] ?? (typed ? undefined : picked?.own ? picked : held && { key: picked!.key, model: held });
  const model = current?.model, name = model?.name ?? current?.own?.name;
  const owner = (row: CatalogueRow | undefined) => row?.model?.maker ?? row?.own?.maker ?? "", wishOf = (row: CatalogueRow | undefined): Pick<RunChoice, "effort" | "account"> => ({ ...wishes[owner(row)], ...written !== undefined && { effort: written } }), wish = wishOf(current);
  const hope = (change: Pick<RunChoice, "effort" | "account">) => { setWishes({ ...wishes, [owner(current)]: { ...wish, ...change } }); if ("effort" in change) setByHand(typed); };
  /** 按这一行理顺以后的选择。照着写的名字没有报告过什么，要的原样带上。 */
  const fitted = (row: CatalogueRow): RunChoice => {
    const { effort, account } = wishOf(row), asked = { model: row.model?.id ?? row.own!.name, ...(effort === undefined ? {} : { effort }), ...(account === undefined ? {} : { account }), ...(pace === undefined ? {} : { tier: pace }) };
    return row.model ? fitRun(asked, models, efforts, accounts) : asked;
  };
  const draft = current && fitted(current), seen = model && modelOn(model, draft?.account), steps = effortsOf(seen, efforts);
  const refusal = (row: CatalogueRow | undefined) => !row ? words.model.choose : row.model && row.model.id !== value.model ? row.model.unavailable : undefined;

  const go = useLatest((row: CatalogueRow) => {
    setPicked(row);
    setAimed({ query: typed, key: row.key });
    // 看中了它，写的那一档就算数，清掉搜索框也还在。
    if (written !== undefined) setWishes({ ...wishes, [owner(row)]: wishOf(row) });
  });
  const settle = useLatest((row: CatalogueRow | undefined) => {
    if (!row || refusal(row)) return;
    const next = fitted(row);
    if (row.own) onName?.(row.own.name, row.own.maker, next);
    else if (!same(next, chosen)) onChange(next);
    onOpenChange(false);
  });

  useLayoutEffect(() => { if (list.current) list.current.scrollTop = 0; }, [typed, maker]);
  useVisibleRow(list, at, rows);

  // 换页后焦点跟过去：往里走落在返回上，回来落在刚才离开的地方。
  const before = useRef(page);
  useLayoutEffect(() => {
    const from = before.current, find = (mark: string) => side.current?.querySelector<HTMLElement>(`[data-${mark}]`);
    before.current = page;
    if (from === page) return;
    (page === "accounts" || page === "setup" && from === "models" ? find("back") : from === "accounts" ? find("accounts") : search.current)?.focus({ preventScroll: true });
  }, [page]);
  /** 窄的时候名单和能调的各占一页。 */
  const paged = () => !list.current?.getClientRects().length;
  const back = () => setPage(page === "accounts" && paged() ? "setup" : "models");

  const keys = (event: KeyboardEvent) => {
    if (isComposing(event) || event.altKey || event.shiftKey) return;
    if (event.key === "Enter" && !event.ctrlKey && !event.metaKey) {
      event.preventDefault();
      if (!event.repeat) settle(current);
      return;
    }
    // Home、End 归搜索框里的光标，按住 Ctrl 才是名单的头尾。
    const edge = event.key === "Home" || event.key === "End";
    if (edge !== (event.ctrlKey || event.metaKey)) return;
    const to = stride(event.key, at, rows.length, { page: 8 });
    if (to === null) return;
    event.preventDefault();
    go(rows[to]!);
  };
  // 对话框画在别处，按键却会顺着组件传给它外面的输入栏和表单，所以到这里为止。
  const outer = (event: KeyboardEvent) => {
    // 按住 Ctrl 的上下键调强度，在搜索框里也行：向上更深入，最下面是默认。
    if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && (event.key === "ArrowUp" || event.key === "ArrowDown") && page !== "accounts" && steps?.length && !isComposing(event)) {
      event.preventDefault();
      const ladder = [undefined, ...steps.map(({ id }) => id)], to = ladder.indexOf(draft?.effort) + (event.key === "ArrowUp" ? 1 : -1);
      if (to >= 0 && to < ladder.length) { hope({ effort: ladder[to] }); setStepped(true); }
    }
    if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey && !isTyping(event.target) && !paged()) search.current?.focus();
    event.stopPropagation();
  };

  const roving = useRoving({ selector: "[role=radio]", orientation: "both", onMove: node => setMaker(node.dataset.maker) });
  const several = makers.length > 1, two = models.some(({ description, accepts, cost }) => description || accepts?.length || cost);
  const adjustable = !!levels || tiers.length > 0 || accounts.length > 0 || !!end, beside = adjustable || models.some(rich);
  const effort = draft?.effort === undefined ? undefined : effortName(words, efforts, draft.effort), tier = tiers.find(item => item.id === (draft?.tier ?? tiers[0]?.id)), account = accounts.find(item => item.id === draft?.account);
  const chosenMaker = makers.find(({ name }) => name === maker), found = maker === undefined ? total : counts.get(maker) ?? 0;
  const canName = !!onName && (makers.length ? makers.some(one => one.named && (maker === undefined || one.name === maker)) : true);
  // 高矮由整份名单定，边搜边变的只有里面的行。
  const tall = Math.min(540, Math.max(beside ? 380 : several ? 220 : 120, models.length * (two ? 48 : 36) + (several ? makers.length * 32 : 0) + 16));
  const told = typeof note === "function" ? draft && note(draft) : note ? { text: note } : undefined;
  const stop = refusal(current), rank = (id: string | undefined) => efforts.findIndex(item => item.id === id), theirs = current ? accountsOf({ maker: owner(current) || undefined, accounts: model?.accounts }, accounts) : none;
  // 要的那一档这里没有时，说清楚换成了什么。
  const moved = !levels || wish?.effort === undefined || wish.effort === draft?.effort ? undefined : steps?.length === 0 ? words.effort.fixed
    : draft?.effort !== undefined && rank(draft.effort) < rank(wish.effort) ? words.effort.lowered(effort!) : words.effort.swapped(effortName(words, efforts, wish.effort), effortName(words, efforts, draft?.effort));

  const heading = (section: CatalogueSection) => {
    if (section.kind === "recent") return words.model.recent;
    if (section.kind === "own") return words.model.own;
    if (section.kind === "found") return words.model.found(section.rows.length) + (written === undefined ? "" : ` · ${words.effort.current(effortName(words, efforts, written))}`);
    if (section.kind === "minor") return several && section.maker ? `${section.maker} · ${words.model.more}` : words.model.more;
    return several ? section.maker : undefined;
  };
  const tab = (key: string | undefined, label: string, count: number, mark?: ReactNode) => (
    <button key={key ?? ""} type="button" role="radio" aria-checked={maker === key} tabIndex={maker === key ? 0 : -1} data-maker={key} data-empty={count === 0 || undefined}
      className="du-prompt-model-maker" onMouseDown={event => event.preventDefault()} onClick={() => setMaker(key)}>
      {mark}<span>{label}</span><small>{count || "–"}</small>
    </button>
  );

  let place = 0;
  const names = (
    <div className="du-prompt-model-names">
      <div ref={list} id={id} role="listbox" aria-label={words.model.title} className="du-prompt-model-list" data-two={two || undefined}>
        {sections.map((section, i) => {
          const title = heading(section), mixed = several && (section.kind === "recent" || section.kind === "found" && maker === undefined || section.kind === "own");
          return (
            <div key={section.key} role="group" aria-labelledby={title ? `${id}-s${i}` : undefined}>
              {title && <div id={`${id}-s${i}`} className="du-prompt-model-head">{section.kind === "maker" && section.maker && <Mark maker={section.maker} makers={makers} size="xs" />}{title}{section.kind === "maker" && <small>{section.rows.length}</small>}</div>}
              {section.rows.map(row => <ModelRow key={row.key} row={row} id={`${id}-${place++}`} active={row === rows[at]} inUse={!!row.model && row.model.id === value.model} mixed={mixed} two={two} makers={makers}
                twin={!!row.model && twice.has(`${row.model.maker}\u0000${row.model.name}`)} onSelect={go} onSettle={settle} />)}
            </div>
          );
        })}
        {rows.length === 0 && <div className="du-prompt-model-none">
          <p>{typed ? words.model.nowhere(typed) : chosenMaker?.note ?? (maker === undefined ? words.model.none : words.model.unlisted)}</p>
          {!typed && canName && <p>{words.model.nameIt}</p>}
        </div>}
      </div>
      {typed && maker !== undefined && total > found && <TextButton className="du-prompt-model-wider" onMouseDown={event => event.preventDefault()} onClick={() => setMaker(undefined)}>{words.model.elsewhere(total)}</TextButton>}
    </div>
  );

  const about = !current ? <p className="du-prompt-model-blank">{words.model.choose}</p> : <>
    <button type="button" data-back="" className="du-prompt-menu-back du-prompt-panel-back du-prompt-model-back" onClick={back}><Icon name="chevronLeft" size="md" /><span>{words.model.title}</span></button>
    <div className="du-prompt-model-about">
      <h3>{(model?.maker ?? current.own?.maker) && <Mark maker={(model?.maker ?? current.own!.maker)!} makers={makers} size="sm" />}<span>{name}</span></h3>
      {model ? codeOf(model) !== model.name && <code title={words.model.id}>{codeOf(model)}</code> : <p>{words.model.ownDetail}</p>}
      {model?.unavailable && <p data-tone="warning">{model.unavailable}</p>}
      {seen?.description && <p>{seen.description}</p>}
      {seen && (seen.context || seen.maxContext || seen.accepts || seen.features?.length ? <ul>
        {seen.context ? <li>{varies(seen, "context") ? words.model.contextFrom(seen.context) : words.model.context(seen.context)}</li> : <li data-unknown="">{words.model.contextUnknown}</li>}
        {seen.maxContext && seen.maxContext !== seen.context ? <li>{words.model.ceiling(seen.maxContext)}</li> : null}
        {seen.accepts?.length === 0 && <li>{words.model.textOnly}</li>}{seen.accepts?.map(kind => <li key={kind}>{words.model.accepts[kind]}</li>)}{seen.features?.map(name => <li key={name}>{name}</li>)}
      </ul> : <p className="du-prompt-model-silent">{words.model.silent}</p>)}
      {(["context", "maxContext", "accepts", "features"] as const).some(fact => varies(seen, fact)) && <p className="du-prompt-model-silent">{words.model.perAccount}</p>}
      {model?.cost && <p>{model.cost}</p>}
    </div>
    {draft && levels && <div className="du-prompt-panel-section" onKeyDown={event => { if (event.key === "Enter" && isTyping(event.target)) keys(event); }}>
      <h3 className="du-prompt-panel-title">{words.effort.title}{!!steps?.length && <span className="du-prompt-model-keys"><Shortcut plain keys="mod+up" /><Shortcut plain keys="down" /></span>}</h3>
      <EffortControl efforts={efforts} value={draft.effort} model={seen} onChange={effort => { hope({ effort }); setStepped(false); }} />
    </div>}
    {draft && tiers.length > 0 && <div className="du-prompt-panel-section">
      <h3 className="du-prompt-panel-title">{words.tier.title}</h3>
      <Segments block label={words.tier.title} value={tier?.id} options={tiers.map(item => ({ value: item.id, label: item.name, icon: item.icon, disabledReason: item.unavailable, hint: item.description }))} onChange={setPace} />
      {tier?.description && <p className="du-prompt-panel-note">{tier.description}</p>}
    </div>}
    {draft && theirs.length > 0 && <button type="button" data-accounts="" className="du-prompt-panel-row" onClick={() => setPage("accounts")}>
      <Icon name="person" size="md" /><span>{words.account.title}</span><small data-tone={account && account.state !== "ready" ? "warning" : undefined}>{account ? accountSummary(account, words) : words.account.auto}</small><Icon name="chevronRight" size="sm" />
    </button>}
    {end && <div className="du-prompt-panel-section">{end}</div>}
  </>;

  return (
    <div className="du-prompt-catalogue-host" onKeyDown={outer}>
      <Dialog open={open} onOpenChange={(next, why) => { if (why === "escape" && (page === "accounts" || page === "setup" && paged())) back(); else onOpenChange(next); }} title={title ?? words.model.choose} width={beside ? "xl" : several ? "lg" : "md"} flush className="du-prompt-catalogue" initialFocus={search} {...returnFocus && { returnFocus }}
        footerStart={<div className="du-prompt-model-said">
          <span>{name ? <><b>{name}</b>{[several && (model?.maker ?? current?.own?.maker), effort, tier !== tiers[0] && tier?.name, account?.name].filter(Boolean).map(word => ` · ${word}`)}</> : words.model.count(models.length)}</span>
          {current && (stop ?? moved ?? model?.caution) && <small role="status" data-tone={stop ? "warning" : undefined}>{stop ?? moved ?? model?.caution}</small>}
          {!stop && told && <small role="status" data-tone={told.tone}>{told.text}</small>}
        </div>}
        footer={<>
          {beside && current && page === "models" && <Button className="du-prompt-model-adjust" icon="sliders" onClick={() => setPage("setup")}>{words.model.settings}</Button>}
          <DialogClose><Button>{words.cancel}</Button></DialogClose>
          <Button variant="solid" tone="accent" disabledReason={stop} aria-label={name ? words.model.useOne(name) : undefined} onClick={() => settle(current)}>{words.model.use}</Button>
        </>}>
        <div className="du-prompt-model-page" data-page={page} data-beside={beside || undefined}>
          <div className="du-prompt-model-search">
            <SearchField ref={search} value={query} onChange={setQuery} label={words.model.search} aria-controls={id} aria-autocomplete="list" spellCheck={false} autoComplete="off"
              aria-activedescendant={at >= 0 ? `${id}-${at}` : undefined} onKeyDown={keys} />
            <span role="status" className="du-foundation-hidden">{typed ? words.model.found(found) : ""}</span>
            <span role="status" className="du-foundation-hidden">{stepped ? words.effort.current(effortName(words, efforts, draft?.effort)) : ""}</span>
          </div>
          <div className="du-prompt-model-columns" style={{ flexBasis: tall }}>
            {several && <div role="radiogroup" aria-label={words.model.makers} className="du-prompt-model-makers" onKeyDown={roving}>
              {tab(undefined, words.model.all, total)}
              {makers.map(one => tab(one.name, one.name, counts.get(one.name) ?? 0, <Mark maker={one.name} makers={makers} size="xs" />))}
            </div>}
            {names}
            {beside && <div ref={side} className="du-prompt-model-side">
              {page === "accounts" && draft ? <>
                <button type="button" data-back="" className="du-prompt-menu-back du-prompt-panel-back" onClick={back}><Icon name="chevronLeft" size="md" /><span>{words.account.title}</span></button>
                <AccountOptions accounts={accounts} value={draft.account ?? null} onSignIn={onSignIn} onRefresh={onRefreshAccount} onManage={onManageAccounts} maker={owner(current) || undefined} only={model?.accounts}
                  onChange={account => { hope({ account }); back(); }} />
              </> : about}
            </div>}
          </div>
        </div>
      </Dialog>
    </div>
  );
}

interface ModelRowProps {
  row: CatalogueRow;
  id: string;
  active: boolean;
  inUse: boolean;
  /** 几家混在一起，行里要写明是谁的。 */
  mixed: boolean;
  two: boolean;
  /** 同一家里还有一个同名的，要把编号写出来。 */
  twin: boolean;
  makers: readonly ModelMaker[];
  onSelect: (row: CatalogueRow) => void;
  onSettle: (row: CatalogueRow) => void;
}

// 上下走一步只有两行变样，几百行里其余的不必重画。
const ModelRow = memo(function ModelRow({ row, id, active, inUse, mixed, two, twin, makers, onSelect, onSettle }: ModelRowProps) {
  const words = usePromptWords(), { model, own, ranges } = row, maker = model?.maker ?? own?.maker, by = mixed ? maker : undefined;
  const detail = [by, model?.description, model?.accepts?.length ? words.list(model.accepts.map(kind => words.model.accepts[kind])) : "", model?.cost].filter(Boolean).join(" · ");
  const trail = [!two && by, model?.unavailable ?? (model?.context ? words.amount(model.context) : "")].filter(Boolean).join(" · ");
  return (
    <div id={id} role="option" aria-selected={active} aria-disabled={model?.unavailable ? true : undefined} data-active={active} className="du-prompt-model"
      // 焦点留在搜索框，点完接着能用上下键。
      onMouseDown={event => event.preventDefault()} onClick={() => onSelect(row)} onDoubleClick={() => onSettle(row)}>
      {mixed && maker && <Mark maker={maker} makers={makers} size={two ? "sm" : "xs"} />}
      <span className="du-prompt-model-body">
        <span className="du-prompt-model-line">
          <span className="du-prompt-model-name" title={model?.name ?? own?.name}><Marked text={(model?.name ?? own?.name)!} ranges={ranges} /></span>
          {twin && <code>{codeOf(model!)}</code>}
          {inUse && <span className="du-prompt-model-now">{words.model.inUse}</span>}
          {model?.tags?.map(tag => <Badge key={tag} size="sm" tone="accent" title={tag}>{tag}</Badge>)}
        </span>
        {two && detail && <span className="du-prompt-model-detail">{detail}</span>}
      </span>
      {trail && <span className="du-prompt-model-trail" title={trail}>{trail}</span>}
      <Icon name="check" size="md" className="du-prompt-model-check" />
    </div>
  );
});
