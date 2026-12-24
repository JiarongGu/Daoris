import type { Visit } from "../core/navigation.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Mark } from "../atoms/mark.tsx";
import { Heading, Paragraph } from "../atoms/text.tsx";
import { Loading } from "../molecules/notice.tsx";
import "./standby.css";

/// The page before there is one: still being read, out of reach, or gone from the record. Each says what the person can do about it.
export const Standby = part(function Standby({ store, visit }: { store: Store; visit: Visit }) {
  const { place, status, refusal } = store.read();
  const gone = !refusal && !!place && place !== "home" && !!status?.ready;
  return <Box region="standby" padding="wide" role={refusal ? "alert" : "status"}>
    <Mark />
    {refusal ? <>
      <Heading>{say(refusal.words)}</Heading>
      <Paragraph tone="soft">{refusal.text ?? ui("standby.kept")}</Paragraph>
      <Button variant="primary" onClick={store.retry}>{ui("retry")}</Button>
    </> : gone ? <>
      <Heading>{ui("standby.gone")}</Heading>
      <Button onClick={() => visit("home", "compose")}>{ui("views.home")}</Button>
    </> : <Loading>{ui("views.replaying")}</Loading>}
  </Box>;
});
