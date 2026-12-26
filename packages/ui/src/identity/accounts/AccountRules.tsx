import type { RootProps } from "../../foundation/utils.ts";
import type { Account, AccountRule, Place, Provider } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { Badge, Field, Select, renderIcon } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/accounts.css";

export interface AccountRulesProps extends RootProps<HTMLElement> {
  providers: readonly Provider[];
  accounts: readonly Account[];
  /** 从大到小排，前面的是后面的上级。第一处没有上级，不能沿用。 */
  places: readonly Place[];
  rules: readonly AccountRule[];
  onChange: (rule: AccountRule) => unknown;
  /** 某个账号不能用在某处的原因，例如组织的账号不许用于个人项目。 */
  refuse?: (place: Place, account: Account) => string | undefined;
}

/** 哪里用哪个账号。个人、组织与项目分开定，没定的沿用上级，并写出沿用的结果。 */
export function AccountRules({ providers, accounts, places, rules, onChange, refuse, className, style, ref }: AccountRulesProps) {
  const words = useAccessWords().rules, report = useReport({ onChange });
  const find = (place: string, provider: string) => rules.find((rule) => rule.place === place && rule.provider === provider);
  const say = (rule: AccountRule | undefined) => (rule?.use === "none" ? words.none : rule?.use === "only" ? accounts.find((one) => one.id === rule.account)?.name ?? words.missing : words.auto);
  /** 往上找，第一处自己定了的算数。 */
  const above = (at: number, provider: string) => { for (let up = at - 1; up >= 0; up -= 1) { const rule = find(places[up]!.id, provider); if (rule && rule.use !== "inherit") return rule; } return undefined; };
  const shown = providers.filter((provider) => accounts.some((account) => account.provider === provider.id));
  return (
    <Panel className={className} style={style} ref={ref} title={words.title} description={words.detail}>
      <ul className="du-identity-list">
        {places.map((place, at) => (
          <li key={place.id} className="du-identity-rule">
            <div className="du-identity-rule-place">{renderIcon(place.icon ?? "folder", "md")}<span><strong>{place.name}</strong>{place.description && <small>{place.description}</small>}</span></div>
            <div className="du-identity-rule-picks">
              {shown.map((provider) => {
                const rule = find(place.id, provider.id), key = `${place.id}\n${provider.id}`;
                const own = !rule || rule.use === "inherit" ? (at ? "inherit" : "auto") : rule.use === "only" ? `only:${rule.account ?? ""}` : rule.use;
                return (
                  <div key={provider.id}>
                    <Field label={provider.name} size="sm" disabled={!!rule?.managed || report.busy(key)}>
                      <Select value={own} options={[
                        ...(at ? [{ value: "inherit", label: words.inherit(say(above(at, provider.id))) }] : []),
                        { value: "auto", label: words.auto, description: words.autoDetail },
                        ...accounts.filter((account) => account.provider === provider.id).map((account) => ({
                          value: `only:${account.id}`, label: account.name, group: words.only, disabled: refuse?.(place, account) ?? false, end: account.owner && <Badge size="sm">{account.owner}</Badge>,
                        })),
                        { value: "none", label: words.none, group: words.block },
                      ]} onChange={(next: string | null) => {
                        if (!next || next === own) return;
                        const [use, account] = next.startsWith("only:") ? ["only" as const, next.slice(5)] : [next as AccountRule["use"], undefined];
                        report.send("onChange", [{ place: place.id, provider: provider.id, use, ...(account ? { account } : {}) }], key);
                      }} />
                    </Field>
                    {rule?.managed && <ManagedMark managed={rule.managed} />}
                    <Trouble of={report} at={key} />
                  </div>
                );
              })}
            </div>
          </li>
        ))}
      </ul>
    </Panel>
  );
}
