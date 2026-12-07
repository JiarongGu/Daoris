import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { CommandItem } from "./command-item.tsx";

const none = () => {};

/// The option the arrows are on, one with its key, and one with what it is about.
export function Fixture() {
  return (
    <Box as="ul" className="gallery-list gallery-wide" role="listbox" label={ui("palette.label")}>
      <CommandItem id="gallery-1" title={ui("place.accounts")} combo="Ctrl+," active onPress={none} onHover={none} />
      <CommandItem id="gallery-2" title={ui("keys.title")} combo="Ctrl+/" active={false} onPress={none} onHover={none} />
      <CommandItem id="gallery-3" title="Rebuild the gallery" detail="daoris · main · builder" active={false} onPress={none} onHover={none} />
    </Box>
  );
}
