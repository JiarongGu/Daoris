import { useState } from "react";
import { Button } from "./button.tsx";
import { ui } from "../core/translate.ts";
import "./diff.css";

export function Diff({ text, send }: { text: string; send?: (lines: string) => void }) {
  const [selected, select] = useState(new Set<number>());
  const lines = text.split("\n");
  if (lines.at(-1) === "") lines.pop();
  const chosen = lines.filter((_, i) => selected.has(i));
  return <>
    {send && <Button disabled={!chosen.length} onClick={() => {
      send(chosen.join("\n"));
      select(new Set());
    }}>{ui("inspect.send")} · {chosen.length}</Button>}
    <div className="diff" role="group" aria-label={ui("inspect.changes")}>
      {lines.map((line, i) => {
        const header = line.startsWith("@@") || /^(diff |index |--- |\+\+\+ )/.test(line);
        return <label key={i} className={header ? "hunk" : line.startsWith("+") ? "addition" : line.startsWith("-") ? "removal" : ""}>
          {send && <input type="checkbox" aria-label={ui("inspect.select", { number: String(i + 1) })} checked={selected.has(i)}
            onChange={event => {
              const next = new Set(selected);
              if (event.target.checked) next.add(i); else next.delete(i);
              select(next);
            }} />}
          <span>{line}{"\n"}</span>
        </label>;
      })}
    </div>
  </>;
}
