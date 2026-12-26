/* 实际用了什么。与所选不同要看得出，没有报告的照实写未报告。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { PickerChip } from "../parts/Chip.tsx";
import type { AccountOption, EffortOption, ModelOption, RunChoice, RunReport, TierOption } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { compareRun, type RunField } from "./run.ts";
import "../styles/catalogue.css";
import "../styles/pickers.css";

export interface RunReadoutProps extends RootProps<HTMLButtonElement> {
  wanted: RunChoice;
  ran: RunReport;
  models?: readonly ModelOption[];
  efforts?: readonly EffortOption[];
  accounts?: readonly AccountOption[];
  tiers?: readonly TierOption[];
}

export function RunReadout({ wanted, ran, models = [], efforts = [], accounts = [], tiers = [], className, style, ref }: RunReadoutProps) {
  const words = usePromptWords();
  const lists: Record<RunField, readonly { id: string; name: string }[]> = { model: models, effort: efforts, account: accounts, tier: tiers };
  const name = (field: RunField, id: string | undefined) => id === undefined ? undefined : lists[field].find(item => item.id === id)?.name ?? id;
  const rows = compareRun(wanted, ran).filter(row => row.wanted !== undefined || row.ran !== undefined);
  const differs = rows.some(row => row.differs);
  const reported = [name("model", ran.model), name("effort", ran.effort)].filter(Boolean);
  const text = reported.length ? reported.join(" · ") : words.run.unreported;
  return (
    <PickerChip style={style} ref={ref} className={cx("du-prompt-readout", className)} icon={differs ? "alert" : undefined} tone={differs ? "warning" : "neutral"} arrow={false} title={words.run.ran} width={330} align="end" aria-label={`${words.run.ran}：${text}${differs ? `，${words.run.differs}` : ""}`}
      panel={() => (
        <div className="du-prompt-panel-section">
          <table className="du-prompt-compare">
            <thead><tr><td /><th scope="col">{words.run.wanted}</th><th scope="col">{words.run.ran}</th></tr></thead>
            <tbody>{rows.map(row => (
              <tr key={row.field} data-differs={row.differs || undefined}>
                <th scope="row">{words.run.field[row.field]}</th><td>{name(row.field, row.wanted) ?? words.auto}</td>
                <td data-missing={row.ran === undefined || undefined}>{name(row.field, row.ran) ?? words.run.unreported}{row.differs && <Icon name="alert" size="sm" label={words.run.differs} />}</td>
              </tr>
            ))}</tbody>
          </table>
          {ran.reason && <p className="du-prompt-panel-note">{ran.reason}</p>}
        </div>
      )}>
      {words.run.ran} {text}
    </PickerChip>
  );
}
