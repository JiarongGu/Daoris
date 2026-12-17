import en from "../../locales/en.json" with { type: "json" };
import zh from "../../locales/zh-Hans.json" with { type: "json" };
import type { Cast, Words } from "../gen/views.ts";
import { now } from "./clock.ts";

type Key = keyof typeof en;
const system = navigator.language.toLowerCase().startsWith("zh") ? "zh-Hans" : "en";
export const languageNames = [en["settings.language"], zh["settings.language"]];
export let lang: "en" | "zh-Hans" = system;
let catalogue: Record<Key, string> = lang === "zh-Hans" ? zh : en;

export function setLanguage(choice: string) {
  lang = choice === "en" || choice === "zh-Hans" ? choice : system;
  catalogue = lang === "zh-Hans" ? zh : en;
  if (typeof document !== "undefined") document.documentElement.lang = lang;
}

const han = /\p{Script=Han}/u, latin = /[A-Za-z0-9]/, wide = /[\p{Script=Han}　-〿！-／：-＠［-｀｛-･“”‘’]/u;

/// Whether Chinese typography spaces two neighbours: a Han character beside a Latin letter or a digit.
const spaced = (a: string, b: string) => (han.test(a) && latin.test(b)) || (latin.test(a) && han.test(b));

/// Where a value meets its Chinese sentence, the two joined as Chinese typography writes them: a Han character and a Latin letter or digit spaced, and the sentence's own
/// space beside a value (the catalogue spaces every `{value}` from Chinese) dropped where Han or full-width punctuation stands on both sides of it.
function join(said: string, piece: string): string {
  if (!said || !piece) return said + piece;
  if (said.length > 1 && said.endsWith(" ") && wide.test(said.at(-2)!) && wide.test(piece[0]!)) return said.slice(0, -1) + piece;
  if (piece.length > 1 && piece.startsWith(" ") && wide.test(said.at(-1)!) && wide.test(piece[1]!)) return said + piece.slice(1);
  return said + (spaced(said.at(-1)!, piece[0]!) ? " " : "") + piece;
}

export function ui(key: Key, args: Record<string, string> = {}): string {
  const pieces = (catalogue[key] ?? key).split(/(\{\w+\})/).map((piece, i) =>
    i % 2 === 0 ? piece : args[piece.slice(1, -1)] ?? piece);
  return lang === "zh-Hans" ? pieces.reduce(join, "") : pieces.join("");
}

export function say(words: Words): string {
  return ui(words.key as Key, words.args);
}

export const pressLabel = (name: string) => say({ key: "press." + name });

export function label(words?: Words, text?: string) {
  return words ? say(words) : text;
}

export function cast(value?: Cast, missing?: Words) {
  return [label(missing), value?.provider, value?.model, value?.effort, value?.account].filter(Boolean).join(" · ");
}

/// A time for a list: the clock when it is today, else the day, as the language writes them. Reading the clock to format is the core's; a wait is never judged by it.
export function short(iso: string): string {
  const at = new Date(iso);
  const today = at.toDateString() === new Date(now()).toDateString();
  return new Intl.DateTimeFormat(lang, today ? { timeStyle: "short" } : { month: "short", day: "numeric" }).format(at);
}

export function instant(iso: string): string {
  // A first retry can be only five seconds after the provider reset.
  return new Intl.DateTimeFormat(lang, { dateStyle: "medium", timeStyle: "medium" }).format(new Date(iso));
}
