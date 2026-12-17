import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";

export function Tabs({ panel, label, options, display, value, choose }: {
  panel: string; label: string; options: string[]; display: (key: string) => string;
  value: string; choose: (key: string) => void;
}) {
  return <Box role="tablist" label={label} layout="toolbar" onKeyDown={event => {
    if (event.nativeEvent.isComposing || event.keyCode === 229) return;
    const index = options.indexOf(value);
    const at = event.key === "Home" ? 0 : event.key === "End" ? options.length - 1
      : event.key === "ArrowLeft" ? (index + options.length - 1) % options.length
      : event.key === "ArrowRight" ? (index + 1) % options.length : -1;
    if (at < 0) return;
    event.preventDefault();
    event.currentTarget.querySelectorAll<HTMLElement>("[role=tab]")[at]?.focus();
    choose(options[at]!);
  }}>
    {options.map(key => <Button key={key} role="tab" id={panel + "-" + key} aria-selected={value === key}
      aria-controls={panel} tabIndex={value === key ? 0 : -1} variant="ghost" onClick={() => choose(key)}>
      {display(key)}
    </Button>)}
  </Box>;
}
