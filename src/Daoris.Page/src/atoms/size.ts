import { formatBytes } from "@daoris/ui/foundation";
import { lang } from "../core/translate.ts";

/// How large something is, said as the lists say it.
export const size = (bytes: number) => formatBytes(bytes, lang);
