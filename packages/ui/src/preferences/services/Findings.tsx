import type { ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { toneIcon } from "../../foundation/feedback.tsx";
import { Icon } from "../../foundation/icon.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { titleOfKey } from "./Standing.tsx";
import type { ServiceFinding, ServiceTarget } from "./types.ts";
import { useServiceWords, type ServiceWords } from "./words.tsx";
import "./services.css";

function describe(words: ServiceWords, found: ServiceFinding): { title: ReactNode; note?: ReactNode; tone: Tone; kind?: string } {
  const { plugin, layer } = found.target, where = layer ? `${plugin} · ${titleOfKey(words, layer)}` : plugin;
  switch (found.what) {
    case "failed": return { title: words.failed(plugin), note: found.text ?? words.failedNote, tone: "danger" };
    case "gone": return { title: words.gone(where), note: words.goneNote, tone: "danger" };
    case "untaken": return { title: words.untakenBy(where), note: words.untakenNote(found.kinds.join("、")), tone: "warning", kind: found.kinds[0] };
    case "waiting": return { title: `${where} · ${words.stances[found.does]} · ${words.held(found.waiting)}`, note: words.heldNote(found.inHand), tone: "info", kind: found.kinds[0] };
    case "told": return { title: found.title, note: found.note, tone: found.tone ?? "warning" };
  }
}

export interface ServiceFindingsProps {
  /** 用 serviceFindings 从读数里取，也可以加上宿主自己知道的。 */
  findings: readonly ServiceFinding[];
  /** 现在有没有读数。没有就不说“没有问题”。 */
  watched?: boolean;
  onLocate?: (target: ServiceTarget) => void;
  onOpenKind?: (kind: string) => void;
}

/** 需要留意的地方。每一条写明凭什么这样说，并能直接走到那一处。 */
export function ServiceFindings({ findings, watched = true, onLocate, onOpenKind }: ServiceFindingsProps) {
  const words = useServiceWords();
  if (!findings.length) return <p className="du-preferences-well" role="status"><Icon name={watched ? "success" : "eyeOff"} size="sm" />{watched ? words.allWell : words.unknownYet}</p>;
  return <section className="du-preferences-findings" aria-label={words.findings}>
    <h3>{words.findings}<span>{findings.length}</span></h3>
    <ul>{findings.map((found) => {
      const { title, note, tone, kind } = describe(words, found);
      return <li key={found.id} data-tone={tone}>
        <Icon name={toneIcon[tone]} size="md" />
        <div><strong>{title}</strong>{note && <p>{note}</p>}</div>
        <div className="du-preferences-finding-actions">
          {kind && onOpenKind && <Button size="xs" variant="ghost" onClick={() => onOpenKind(kind)}>{words.whoTakes}</Button>}
          {onLocate && <Button size="xs" icon="target" onClick={() => onLocate(found.target)}>{words.locate}</Button>}
        </div>
      </li>;
    })}</ul>
  </section>;
}
