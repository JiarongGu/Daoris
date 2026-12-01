import { useEffect } from "react";
import { lang, setLanguage } from "./translate.ts";
import { useRow } from "./views.tsx";

/// The owner's theme and language, the two preference rows every place carries (the value each holds is the row's class). The theme goes on the root as `data-theme` (the
/// system's own where it is `system`); the language is taken before anything draws, and the language in force is returned so the window can draw again where it moves.
/// The page chooses nothing: the unit keeps both, and a press on the Settings place changes them.
export function useAppearance(): string {
  const theme = useRow("preference/theme")?.class ?? "system";
  setLanguage(useRow("preference/language")?.class ?? "system");
  useEffect(() => {
    const root = document.documentElement;
    if (theme === "light" || theme === "dark") root.dataset.theme = theme;
    else delete root.dataset.theme;
  }, [theme]);
  return lang;
}
