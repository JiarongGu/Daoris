import { renderIcon, type IconSource } from "../../foundation/Icon.tsx";

/** What stands before a name: an icon's name, or an element. `null` and `false` draw nothing, so a condition can be written in place. */
export type IconLike = IconSource | null | false;
export const drawIcon = (icon: IconLike | undefined) => icon ? renderIcon(icon) : null;
