import en from "../../locales/en.json" with { type: "json" };
import zh from "../../locales/zh-Hans.json" with { type: "json" };
import type { Label, Wording } from "@daoris/documents";
import type { Cast, Declaration, Refusal, Words } from "../gen/views.ts";
import { now } from "./clock.ts";

type Key = keyof typeof en;
const system = navigator.language.toLowerCase().startsWith("zh") ? "zh-Hans" : "en";
export const languageNames = [en["settings.language"], zh["settings.language"]];
export let lang: "en" | "zh-Hans" = system;
let catalogue: Record<Key, string> = lang === "zh-Hans" ? zh : en;

export const listed = (names: string[]) => new Intl.ListFormat(lang, { type: "conjunction" }).format(names);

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

const labels: Record<Label, Key> = { page: "desk.pageNumber", comment: "desk.comment", picture: "desk.missing.picture", letter: "desk.letter",
  from: "desk.letter.from", to: "desk.letter.to", cc: "desk.letter.cc", date: "desk.letter.date", attached: "desk.letter.attached",
  note: "desk.callout.note", tip: "desk.callout.tip", important: "desk.callout.important", warning: "desk.callout.warning", caution: "desk.callout.caution" };
/// How this window says what a document names without words of its own. For what a person sees and saves. What an agent is handed keeps the package's own words.
export const wording: Wording = (label, value = "") => label === "comment" && value ? ui("desk.commentBy", { name: value }) : ui(labels[label], { number: value });

export function say(words: Words): string {
  return ui(words.key as Key, words.args);
}

/// Why a press was refused, in the host's words and whatever it adds.
export const toldOf = ({ words, text }: Refusal) => [say(words), text].filter(Boolean).join(" ");

/// The settings file every place on this computer shares is called `machine`. The person knows it as this computer.
export const scoped = (words: Words) => say(words.args?.scope === "machine" ? { key: words.key + ".machine" } : words);

/// A way an act can go, with what it was declared to allow.
export const rule = (name: string, declaration?: Declaration) => declaration ? name + " · " + declaration.kind + " · " + declaration.is : name;

export const pressLabel = (name: string) => say({ key: "press." + name });

/// The words for a name from a file, or nothing for one the catalogue doesn't know.
export const named = (key: string) => key in en ? ui(key as Key) : undefined;

export function label(words?: Words, text?: string) {
  return words ? say(words) : text;
}

export function cast(value?: Cast, missing?: Words) {
  return [label(missing), value?.provider, value?.model, value?.effort, value?.account].filter(Boolean).join(" · ");
}

/// A time for a list: the clock when it is today or within the coming day, else the day, with its year once that is over, as the language writes
/// them. Reading the clock to format is the core's; a wait is never judged by it.
export function short(iso: string): string {
  const at = new Date(iso);
  const ahead = +at - now(), near = at.toDateString() === new Date(now()).toDateString() || ahead > 0 && ahead < 86400000;
  const year = at.getFullYear() === new Date(now()).getFullYear() ? undefined : "numeric";
  return new Intl.DateTimeFormat(lang, near ? { timeStyle: "short" } : { year, month: "short", day: "numeric" }).format(at);
}

/// A length of time in its whole units, the largest first.
export function duration(seconds: number): string {
  return ([["day", 86400], ["hour", 3600], ["minute", 60], ["second", 1]] as const).flatMap(([unit, size]) => {
    const count = Math.floor(seconds / size);
    seconds %= size;
    return count ? [new Intl.NumberFormat(lang, { style: "unit", unit, unitDisplay: "long" }).format(count)] : [];
  }).join(" ").replace(/(\d)(?=\p{Script=Han})/gu, "$1 ");
}

/// How long something took, or nothing when it was over at once.
export function took(since: string, ended?: string): string | undefined {
  const seconds = ended ? Math.round((+new Date(ended) - +new Date(since)) / 1000) : 0;
  return seconds > 0 ? duration(seconds) : undefined;
}

/// Whether authored text runs past four lines of the reading column, where a Han character takes the room of two letters.
export function long(text: string): boolean {
  const room = (line: string) => line.length + (line.match(/\p{Script=Han}/gu)?.length ?? 0);
  return text.split("\n").reduce((lines, line) => lines + Math.max(1, Math.ceil(room(line) / 95)), 0) > 4;
}

/// A count short enough to compare at a glance, as the language shortens it.
export const amount = (value: number) => new Intl.NumberFormat(lang, { notation: "compact", maximumFractionDigits: 1 }).format(value);

export function instant(iso: string): string {
  // A first retry can be only five seconds after the provider reset.
  return new Intl.DateTimeFormat(lang, { dateStyle: "medium", timeStyle: "medium" }).format(new Date(iso));
}
