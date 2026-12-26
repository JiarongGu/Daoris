// 各家的账号放在一起管。谁能用、谁要人处理、先用哪个，都在一屏里看清。
import type { RootProps } from "../../foundation/utils.ts";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import type { ReactNode } from "react";
import { nextStep, needsPerson, usable, type NextStep } from "../core/state.ts";
import type { Account, AccountAct, AccountHandlers, Provider } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { handlerOf, useReport, type HandlerArgs, type Reporting } from "../parts/act.ts";
import { Emblem, Handle, Item, LinkStatus, ManagedMark, Panel, ProblemText, Trouble, problemTone } from "../parts/Bits.tsx";
import { Grip } from "../../foundation/Grip.tsx";
import { useReorder } from "../../foundation/reorder.ts";
import { Badge, Button, Empty, Facts, Icon, IconButton, InlineEdit, Menu, Switch, Timestamp, useConfirm, type MenuEntry } from "../parts/shared.ts";
import "../styles/base.css";

/** 归组织管的账号改不了，但登录和检查仍要人自己来。 */
const may = (report: Reporting<AccountHandlers>, account: Account, act: AccountAct) => report.takes(handlerOf(act)) && (account.can?.includes(act) ?? (!account.managed || act === "sign-in" || act === "check"));

/** 停用的账号只画成停用，不拿它背后的处境来催人。 */
const shownState = (account: Account) => (account.enabled === false ? "off" : account.state);

/** 处境对应的那一个主要操作。好好的就没有。 */
const actOf = (step: NextStep) => (step === "check" || step === "enable" ? step : "sign-in");
function takeStep(report: Reporting<AccountHandlers>, { id }: Account, act: ReturnType<typeof actOf>) {
  if (act === "enable") report.send("onEnable", [id, true], id);
  else report.send(act === "check" ? "onCheck" : "onSignIn", [id], id);
}

function useAccountActs(report: Reporting<AccountHandlers>, onOpen?: (account: string) => void) {
  const words = useAccessWords(), w = words.accounts, [ask, question] = useConfirm();
  const leave = (kind: "remove" | "sign-out", account: Account) => () => void ask({
    title: (kind === "remove" ? w.removeAsk : w.signOutAsk)(account.name), description: [kind === "remove" ? w.removeDetail : w.signOutDetail, account.using ? w.usingNow(account.using) : ""].join(""),
    confirmLabel: kind === "remove" ? w.remove : w.signOut, tone: kind === "remove" ? "danger" : "accent", onConfirm: () => report.send(kind === "remove" ? "onRemove" : "onSignOut", [account.id], account.id),
  });
  const menu = (account: Account, at: number, count: number): MenuEntryList => {
    const { id } = account, send = <K extends keyof AccountHandlers>(name: K, args: HandlerArgs<AccountHandlers[K]>) => () => report.send(name, args, id);
    const list: (MenuEntry | false)[] = [
      !!onOpen && { id: "open", label: w.open, icon: <Icon name="info" />, onSelect: () => onOpen(id) },
      may(report, account, "check") && { id: "check", label: w.check, icon: <Icon name="refresh" />, onSelect: send("onCheck", [id]) },
      usable(account.state) && may(report, account, "sign-in") && { id: "sign-in", label: words.next.reconnect, icon: <Icon name="key" />, onSelect: send("onSignIn", [id]) },
      { type: "separator" },
      count > 1 && at > 0 && may(report, account, "move") && { id: "first", label: w.useFirst, icon: <Icon name="arrowUp" />, onSelect: send("onMove", [id, 0]) },
      { type: "separator" },
      account.state !== "signed-out" && may(report, account, "sign-out") && { id: "sign-out", label: w.signOut, icon: <Icon name="logout" />, onSelect: leave("sign-out", account) },
      may(report, account, "remove") && { id: "remove", label: w.remove, icon: <Icon name="trash" />, danger: true, onSelect: leave("remove", account) },
    ];
    const kept = list.filter((entry): entry is MenuEntry => !!entry);
    return kept.some((entry) => entry.type !== "separator") ? kept : [];
  };
  return { menu, question };
}

export interface AccountListProps extends AccountHandlers, RootProps<HTMLElement> {
  providers: readonly Provider[];
  /** 同一家里的次序就是先后：排在前面的先用。 */
  accounts: readonly Account[];
  /** 给了就能从菜单打开单个账号的详情。 */
  onOpen?: (account: string) => void;
  /** 每个账号下面放什么，例如用量。 */
  children?: (account: Account) => ReactNode;
  title?: ReactNode;
  description?: ReactNode;
}

export function AccountList({ providers, accounts, onOpen, children, title, description, className, style, ref, ...acts }: AccountListProps) {
  const words = useAccessWords(), w = words.accounts, report = useReport<AccountHandlers>(acts), { menu, question } = useAccountActs(report, onOpen);
  // 厂家的扩展被移走了，它的账号还在，仍要看得见、删得掉。
  const used: Provider[] = [...new Set([...providers.map((one) => one.id), ...accounts.map((one) => one.provider)])].filter((id) => accounts.some((account) => account.provider === id))
    .map((id) => providers.find((one) => one.id === id) ?? { id, name: id, methods: [] });
  const ready = accounts.filter((account) => account.enabled !== false && usable(account.state)).length;
  const waiting = accounts.filter((account) => account.enabled !== false && needsPerson(account.state)).length;
  return (
    <Panel className={className} style={style} ref={ref} title={title ?? w.title} description={description ?? (accounts.length ? w.summary(accounts.length, ready, waiting) : undefined)}
      actions={accounts.length > 0 && report.takes("onAdd") && <Button size="sm" icon="plus" busy={report.busy("add")} onClick={() => report.send("onAdd", [], "add")}>{w.add}</Button>}>
      <Trouble of={report} at="add" />
      {accounts.length === 0 && <Empty art="plug" title={w.empty} description={w.emptyDetail} actions={report.takes("onAdd") && <Button variant="solid" icon="plus" busy={report.busy("add")} onClick={() => report.send("onAdd", [], "add")}>{w.addFirst}</Button>} />}
      {used.map((provider) => <ProviderAccounts key={provider.id} provider={provider} accounts={accounts.filter((account) => account.provider === provider.id)} report={report} menu={menu}>{children}</ProviderAccounts>)}
      {question}
    </Panel>
  );
}

function ProviderAccounts({ provider, accounts, report, menu, children }: {
  provider: Provider; accounts: readonly Account[]; report: Reporting<AccountHandlers>; menu: (account: Account, at: number, count: number) => MenuEntryList; children?: (account: Account) => ReactNode;
}) {
  const words = useAccessWords(), w = words.accounts;
  const order = useReorder<HTMLUListElement>({ keys: accounts.map(({ id }) => id), name: (at) => accounts[at]!.name, onMove: (from, to) => { const { id } = accounts[from]!; report.send("onMove", [id, to], id); } });
  return (
    <section className="du-identity-group" aria-label={provider.name}>
      <header>
        <Emblem name={provider.name} icon={provider.icon} hue={provider.hue} size="sm" /><h4>{provider.name}</h4>
        {accounts.length > 1 && <small>{w.orderNote}</small>}
        {report.takes("onAdd") && <IconButton icon="plus" size="xs" label={w.addTo(provider.name)} disabledReason={provider.methods.length ? undefined : provider.unavailable ?? words.signIn.noMethod} onClick={() => report.send("onAdd", [provider.id], "add")} />}
      </header>
      <ul className="du-identity-list" {...order.box}>
        {accounts.map((account, at) => {
          const { id } = account, state = shownState(account), step = nextStep(state), act = step && actOf(step), entries = menu(account, at, accounts.length), extra = children?.(account);
          return (
            <Item key={id} {...order.item(at)} quiet={state === "off"}
              start={accounts.length > 1 && (may(report, account, "move") ? <Grip {...order.handle(at)} /> : <span className="du-identity-nogrip" />)}
              title={may(report, account, "rename") ? <InlineEdit value={account.name} label={w.name} onCommit={(next: string) => (next ? report.send("onRename", [id, next], id) : false)} /> : <span>{account.name}</span>}
              tags={<>{account.owner && <Badge size="sm" icon="people">{account.owner}</Badge>}{account.managed && <ManagedMark managed={account.managed} />}</>}
              description={[account.handle && <Handle>{account.handle}</Handle>, account.method, account.plan, !!account.using && w.using(account.using)]}
              below={<><AccountNote account={account} />{extra && state !== "off" && <div className="du-identity-item-extra">{extra}</div>}<Trouble of={report} at={id} /></>}
              side={<>
                <LinkStatus state={state} size="sm" />
                {step && act && act !== "enable" && may(report, account, act) && <Button size="sm" variant={needsPerson(state) ? "solid" : "outline"} busy={report.busy(id)} onClick={() => takeStep(report, account, act)}>{words.next[step]}</Button>}
                {may(report, account, "enable") && <Switch aria-label={w.enable(account.name)} size="sm" checked={account.enabled !== false} disabled={report.busy(id)} onChange={(on: boolean) => report.send("onEnable", [id, on], id)} />}
                {entries.length > 0 && <Menu label={w.more(account.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(account.name)} />} />}
              </>} />
          );
        })}
      </ul>
    </section>
  );
}

/** 要紧的一句：为什么不能用、什么时候恢复、有多少工作在等。好好的就什么都不说。 */
function AccountNote({ account }: { account: Account }) {
  const words = useAccessWords(), w = words.accounts, { state, error, freeAt, expiresAt, waiting } = account;
  if (account.enabled === false) return null;
  return (
    <>
      {error && <ProblemText error={error} tone={problemTone(state)} />}
      {state === "limited" && freeAt !== undefined && <span className="du-identity-note">{w.freeAt} <Timestamp at={freeAt} /></span>}
      {state === "expiring" && expiresAt !== undefined && <span className="du-identity-note">{w.expiresAt} <Timestamp at={expiresAt} /></span>}
      {!!waiting && !usable(state) && <span className="du-identity-note" data-tone="warning">{words.reconnect.waiting(waiting)}</span>}
    </>
  );
}

export interface AccountDetailProps extends AccountHandlers, RootProps<HTMLElement> {
  provider: Provider;
  account: Account;
  /** 用量、可用范围、凭据之类，放在资料下面。 */
  children?: ReactNode;
}

/** 单个账号的全部：处境、资料、能做的事。 */
export function AccountDetail({ provider, account, children, className, style, ref, ...acts }: AccountDetailProps) {
  const words = useAccessWords(), w = words.accounts, report = useReport<AccountHandlers>(acts), { menu, question } = useAccountActs(report);
  const { id } = account, state = shownState(account), step = nextStep(state), act = step && actOf(step), entries = menu(account, 0, 1);
  return (
    <Panel className={className} style={style} ref={ref} aria-label={account.name}>
      <div className="du-identity-hero">
        <Emblem name={provider.name} icon={provider.icon} hue={provider.hue} size="xl" />
        <div>
          <strong>{account.name}</strong>
          <span className="du-identity-item-detail"><span>{provider.name}</span>{account.handle && <Handle>{account.handle}</Handle>}{account.plan && <span>{account.plan}</span>}</span>
        </div>
        <div className="du-identity-acts">
          <LinkStatus state={state} />
          {step && act && may(report, account, act) && <Button size="sm" variant="solid" busy={report.busy(id)} onClick={() => takeStep(report, account, act)}>{words.next[step]}</Button>}
          {entries.length > 0 && <Menu label={w.more(account.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(account.name)} />} />}
        </div>
      </div>
      <AccountNote account={account} />
      <Trouble of={report} at={id} />
      <Facts items={[
        ...(account.method ? [{ term: w.method, value: account.method }] : []),
        ...(account.owner ? [{ term: w.owner, value: account.owner }] : []),
        ...(account.managed ? [{ term: w.managed, value: <ManagedMark managed={account.managed} /> }] : []),
        ...(account.expiresAt !== undefined ? [{ term: w.expires, value: <Timestamp at={account.expiresAt} format="date" /> }] : []),
        ...(account.checkedAt !== undefined ? [{ term: w.checked, value: <Timestamp at={account.checkedAt} /> }] : []),
        ...(account.facts ?? []),
      ]} />
      {children}
      {question}
    </Panel>
  );
}
