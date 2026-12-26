import { useState } from "react";
import { needsPerson } from "../core/state.ts";
import type { Credential, CredentialEvent, FieldSpec, Provider, Report } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Emblem, Item, LinkStatus, ManagedMark, Panel, ProblemText, Trouble } from "../parts/bits.tsx";
import { FormDialog } from "../parts/fields.tsx";
import { SecretField, type SecretFieldProps } from "../parts/secret.tsx";
import { Button, Empty, Icon, IconButton, InlineEdit, Menu, Timestamp, useConfirm, type MenuEntry } from "../parts/shared.ts";
import "../styles/base.css";

export interface CredentialListProps {
  credentials: readonly Credential[];
  onEvent: Report<CredentialEvent>;
  providers?: readonly Provider[];
  /** 添加时要填的格子。不给就没有添加。 */
  addFields?: readonly FieldSpec[];
  recognize?: SecretFieldProps["recognize"];
  /** 新密钥会存在哪里。 */
  store?: string;
}

/** 自带的密钥。只显示结尾几位，能换、能查、能删，写明谁在用它。 */
export function CredentialList({ credentials, onEvent, providers = [], addFields, recognize, store }: CredentialListProps) {
  const words = useAccessWords(), w = words.credentials, report = useReport(onEvent);
  const [adding, setAdding] = useState(false), [changing, setChanging] = useState<string>(), [secret, setSecret] = useState<string>(), [ask, question] = useConfirm();
  const may = (one: Credential, type: CredentialEvent["type"]) => one.can?.includes(type) ?? !one.managed;
  const close = () => { setChanging(undefined); setSecret(undefined); };
  const add = addFields && <Button size="sm" icon="plus" onClick={() => setAdding(true)}>{w.add}</Button>;
  return (
    <Panel title={w.title} description={w.detail} actions={credentials.length > 0 && add}>
      {credentials.length === 0 && <Empty layout="line" title={w.empty} actions={add} />}
      {credentials.length > 0 && (
        <ul className="du-identity-list">
          {credentials.map((one) => {
            const { id } = one, from = providers.find((provider) => provider.id === one.provider);
            const entries: MenuEntry[] = [
              ...(may(one, "check") ? [{ id: "check", label: w.check, icon: <Icon name="refresh" />, onSelect: () => report.send({ type: "check", credential: id }, id) }] : []),
              ...(may(one, "replace") ? [{ id: "replace", label: w.replace, icon: <Icon name="key" />, onSelect: () => { setSecret(""); setChanging(id); } }] : []),
              { type: "separator" as const },
              ...(may(one, "remove") ? [{ id: "remove", label: w.remove, icon: <Icon name="trash" />, danger: true, onSelect: () => void ask({
                title: w.removeAsk(one.name), description: one.usedBy?.length ? w.removeUsed(one.usedBy) : w.removeDetail, confirmLabel: w.remove, tone: "danger", onConfirm: () => report.send({ type: "remove", credential: id }, id),
              }) }] : []),
            ];
            return (
              <Item key={id} mark={<Emblem name={from?.name ?? one.name} icon={from?.icon ?? "key"} hue={from?.hue} />}
                title={may(one, "rename") ? <InlineEdit value={one.name} label={w.name} onCommit={(next: string) => (next ? report.send({ type: "rename", credential: id, name: next }, id) : false)} /> : <span>{one.name}</span>}
                tags={one.managed && <ManagedMark managed={one.managed} />}
                description={[one.tail && <code className="du-identity-tail" aria-label={w.endsWith(one.tail)}>····{one.tail}</code>, one.kind, one.store && w.storedIn(one.store),
                  one.usedAt !== undefined ? <>{w.used} <Timestamp at={one.usedAt} /></> : w.neverUsed, one.expiresAt !== undefined && <>{w.expires} <Timestamp at={one.expiresAt} format="date" /></>, !!one.usedBy?.length && w.usedBy(one.usedBy)]}
                below={<>
                  {one.error && <ProblemText error={one.error} />}
                  {changing === id && (
                    <form className="du-identity-inline-form" onKeyDown={(event) => { if (event.key === "Escape" && !event.defaultPrevented) { event.stopPropagation(); close(); } }}
                      onSubmit={(event) => { event.preventDefault(); if (secret) report.send({ type: "replace", credential: id, secret }, id, close); }}>
                      <SecretField aria-label={w.newSecret(one.name)} value={secret} onChange={setSecret} recognize={recognize} store={one.store ?? store} autoFocus disabled={report.busy(id)} />
                      <div className="du-identity-acts"><Button type="submit" size="sm" variant="solid" disabled={!secret} busy={report.busy(id)}>{w.saveNew}</Button><Button size="sm" variant="ghost" onClick={close}>{words.common.cancel}</Button></div>
                    </form>
                  )}
                  <Trouble of={report} at={id} />
                </>}
                side={<>
                  <LinkStatus state={one.state} size="sm" />
                  {needsPerson(one.state) && changing !== id && may(one, "replace") && <Button size="sm" variant="solid" onClick={() => { setSecret(""); setChanging(id); }}>{w.replace}</Button>}
                  {entries.length > 1 && <Menu label={w.more(one.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(one.name)} busy={report.busy(id)} />} />}
                </>} />
            );
          })}
        </ul>
      )}
      {addFields && <FormDialog open={adding} onOpenChange={setAdding} title={w.addTitle} description={store ? words.secret.storedIn(store) : undefined} fields={addFields} submitLabel={w.addSubmit} recognize={recognize} onSubmit={(values) => onEvent({ type: "add", values })} />}
      {question}
    </Panel>
  );
}
