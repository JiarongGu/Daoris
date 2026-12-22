import type { Row } from "../gen/views.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { DocumentPreview } from "../atoms/document.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Fold } from "../molecules/facts.tsx";
import "./panels.css";

export function Panels({ rows, visit }: { rows: ReadonlyMap<string, Row>; visit: (place: string) => void }) {
  const panels = rows.get("panels");
  if (!panels) return null;
  return <Box region="panels" edge="bottom" padding="inline">
    {panels.children.map(id => {
      const row = rows.get(id);
      const panel = row?.panel;
      return panel && <Fold key={id} summary={<>
        <Text tone="title">{panel.title}</Text><Time brief iso={row!.at} />
      </>}>
        <DocumentPreview path={panel.file ?? ""} text={panel.text} complete />
        {panel.target && <Button onClick={() => visit(panel.target!)}>{ui("inspect.show")}</Button>}
      </Fold>;
    })}
  </Box>;
}
