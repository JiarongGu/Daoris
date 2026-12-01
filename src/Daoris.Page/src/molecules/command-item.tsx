import { Box } from "../atoms/box.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Text } from "../atoms/text.tsx";
import "./command-item.css";

/// One row of the palette: its title, what it is about as one soft line, and the key it is pressed by where it has one. The option the arrows are on is `active`;
/// the pointer moving over one makes it so, and a press chooses it.
export function CommandItem({ id, title, detail, combo, active, onPress, onHover }: { id: string; title: string; detail?: string; combo?: string; active: boolean; onPress: () => void; onHover: () => void }) {
  return (
    <Box as="li" className="command-item" id={id} role="option" aria-selected={active} onMouseMove={onHover} onClick={onPress}>
      <Text tone="title">{title}</Text>
      {detail ? <Text tone="faint">{detail}</Text> : null}
      {combo ? <Kbd>{combo}</Kbd> : null}
    </Box>
  );
}
