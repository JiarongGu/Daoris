/* 账号与各自的额度。每段额度单独画，不相加，没有报告的写明没有报告。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Badge } from "../../foundation/Status.tsx";
import { IconButton, Button, TextButton } from "../../foundation/Button.tsx";
import { useNow, useRoving } from "../../foundation/hooks.ts";
import { Icon, renderIcon } from "../../foundation/Icon.tsx";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { agoText, untilText } from "../core/format.ts";
import { PickerChip } from "../parts/Chip.tsx";
import type { AccountOption, AccountState, Handled, UsageWindow } from "../types.ts";
import { usePromptWords, type PromptWords } from "../words.tsx";
import "../styles/options.css";
import "../styles/pickers.css";

/** 能不能指定它。到了限额也能指定，只是要等。 */
const usable: Record<AccountState, boolean> = { ready: true, limited: true, unchecked: true, "signed-out": false, "signing-in": false, expired: false, off: false };

export const accountSummary = (account: AccountOption, words: PromptWords) => account.state === "ready" ? account.name : `${account.name} · ${words.account.states[account.state]}`;

export function UsageWindows({ windows, now, className, style, ref }: { windows: readonly UsageWindow[]; now: number } & RootProps<HTMLUListElement>) {
  const words = usePromptWords();
  return (
    <ul style={style} ref={ref} className={cx("du-prompt-windows", className)}>
      {windows.map(item => {
        const said = item.value ?? (item.used === undefined ? words.run.unreported : words.percent(item.used));
        const when = item.resets === undefined ? "" : words.resets(untilText(item.resets, now, words));
        return (
          <li key={item.id}>
            <span className="du-prompt-windows-line"><span>{item.label}</span><span>{said}</span></span>
            <MeterTrack label={item.label} share={item.used} text={said} tone={item.level === "spent" ? "danger" : item.level === "close" ? "warning" : "neutral"} />
            {when && <small>{when}</small>}
          </li>
        );
      })}
    </ul>
  );
}

export interface AccountOptionsProps extends RootProps {
  accounts: readonly AccountOption[];
  /** null 是自动选择。 */
  value: string | null;
  onChange: (id: string | null) => void;
  onSignIn?: ((id: string) => Handled) | undefined;
  onRefresh?: ((id: string) => Handled) | undefined;
  onManage?: (() => void) | undefined;
  /** 只列这一家的。 */
  maker?: string | undefined;
  /** 只列这几个。 */
  only?: readonly string[] | undefined;
}

export function AccountOptions({ accounts, value, onChange, onSignIn, onRefresh, onManage, maker, only, className, style, ref }: AccountOptionsProps) {
  const words = usePromptWords();
  const now = useNow(30_000);
  const roving = useRoving({ selector: "[role=radio]", orientation: "vertical" });
  const shown = accounts.filter(account => only ? only.includes(account.id) : !maker || !account.maker || account.maker === maker);
  // 几家的账号列在一起时写明是哪家的，重名也分得清。
  const mixed = new Set(shown.map(account => account.maker)).size > 1;
  const inside = value === null || shown.some(account => account.id === value);
  return (
    <div style={style} ref={ref} className={cx("du-prompt-accounts", className)}>
      <div role="radiogroup" aria-label={words.account.title} onKeyDown={roving}>
        <button type="button" role="radio" aria-checked={value === null} tabIndex={value === null || !inside ? 0 : -1} className="du-prompt-account-main" onClick={() => onChange(null)}>
          <Icon name="sort" size="md" /><span className="du-prompt-account-name"><span>{words.account.auto}</span><small>{words.account.autoDetail}</small></span><span className="du-prompt-radio" aria-hidden="true" />
        </button>
        {shown.map(account => {
          const { id, state } = account;
          const can = usable[state];
          const read = account.windows?.map(item => item.readAt).find(at => at !== undefined);
          return (
            <div key={id} className="du-prompt-account" data-state={state}>
              <button type="button" role="radio" aria-checked={value === id} aria-disabled={can ? undefined : true} tabIndex={value === id ? 0 : -1} className="du-prompt-account-main" onClick={() => { if (can) onChange(id); }}>
                {renderIcon(account.icon ?? "person", "md")}
                <span className="du-prompt-account-name"><span>{account.name}{account.plan && <Badge size="sm" tone="accent">{account.plan}</Badge>}</span>
                  <small data-state={state}>{mixed && account.maker ? `${account.maker} · ` : ""}{words.account.states[state]}{account.note ? ` · ${account.note}` : ""}</small></span>
                <span className="du-prompt-radio" aria-hidden="true" />
              </button>
              {(state === "ready" || state === "limited") && (account.windows?.length ? <UsageWindows windows={account.windows} now={now} /> : <p className="du-prompt-account-none">{words.account.unreported}</p>)}
              {((state === "signed-out" || state === "expired") && onSignIn) || (onRefresh && can) ? (
                <div className="du-prompt-account-acts">
                  {(state === "signed-out" || state === "expired") && onSignIn && <Button size="xs" action={() => onSignIn(id)}>{words.account.signIn}</Button>}
                  {onRefresh && can && <>{read !== undefined && <small>{words.account.read(agoText(read, now, words))}</small>}<IconButton size="xs" icon="refresh" label={`${words.account.refresh}：${account.name}`} hint={words.account.refresh} action={() => onRefresh(id)} /></>}
                </div>
              ) : null}
            </div>
          );
        })}
      </div>
      {onManage && <div className="du-prompt-options-foot"><TextButton tone="neutral" end="arrowUpRight" onClick={onManage} className="du-prompt-link">{words.account.manage}</TextButton></div>}
    </div>
  );
}

export interface AccountPickerProps extends Omit<AccountOptionsProps, "ref">, RootProps<HTMLButtonElement> { disabled?: boolean; folds?: boolean }

export function AccountPicker({ disabled, folds, className, style, ref, ...list }: AccountPickerProps) {
  const words = usePromptWords();
  const { accounts, value, onChange } = list;
  const account = accounts.find(item => item.id === value);
  const trouble = account && account.state !== "ready" && account.state !== "unchecked";
  return (
    <PickerChip className={className} style={style} ref={ref} icon="person" folds={folds} title={words.account.title} width={330} disabled={disabled} tone={trouble ? "warning" : "neutral"} hint={words.account.title} aria-label={words.account.current(account ? accountSummary(account, words) : words.account.auto)}
      panel={close => <div className="du-prompt-panel"><AccountOptions {...list} onChange={id => { onChange(id); close(); }} /></div>}>
      {account ? account.name : words.account.auto}
    </PickerChip>
  );
}
