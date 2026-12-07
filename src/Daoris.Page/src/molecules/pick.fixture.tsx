import { useState } from "react";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { row } from "../gallery/rows.ts";
import { Pick } from "./pick.tsx";

export const rows = ["daoris", "shenora", "sonora"].map((name) => row(`repository/${name}`, { title: { authored: name } }));

/// Three to choose from, one picked; and none to choose from.
export function Fixture() {
  const [picked, setPicked] = useState("repository/daoris");
  return (
    <Box className="gallery-stack">
      <Pick label={ui("place.repositories")} ids={rows.map((r) => r.id)} picked={picked} onPick={setPicked} />
      <Pick label={ui("place.repositories")} ids={[]} picked={undefined} onPick={setPicked} />
    </Box>
  );
}
