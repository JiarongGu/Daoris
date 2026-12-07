import { useState, type ComponentProps } from "react";
import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Field } from "./field.tsx";

/// A field that keeps what is typed into it, from `start`.
function Typed({ start = "", ...rest }: Omit<ComponentProps<typeof Field>, "value" | "onChange"> & { start?: string }) {
  const [value, setValue] = useState(start);
  return <Field {...rest} value={value} onChange={setValue} />;
}

/// Empty with its placeholder, filled, invalid, disabled, a growing box, confidential, a combobox and bare.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Typed label={ui("side.search")} />
      <Typed label={ui("account.rename-label")} start="Work account" />
      <Typed label={ui("account.rename-label")} start="?" invalid />
      <Typed label={ui("account.rename-label")} start="Kept as it was" disabled />
      <Typed label={ui("lines.act.say")} lines={3} start={"Two lines,\nkept as written"} />
      <Typed label={ui("host.setup.act.set")} confidential start="not shown" />
      <Typed label={ui("palette.label")} combo={{ controls: "gallery-options" }} />
      <Typed label={ui("lines.act.say")} lines={2} bare />
    </Box>
  );
}
