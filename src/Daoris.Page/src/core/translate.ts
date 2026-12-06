import type { Key, Text, Words } from "../gen/contract.ts";
import { en, zh } from "../gen/catalogue.ts";

const system = navigator.language.toLowerCase().startsWith("zh") ? "zh-Hans" : "en";

/// The window's language: the owner's choice (`setLanguage`, from the preference row every place carries), else Simplified Chinese where the system asks for it and English
/// otherwise. Authored text is never translated.
export let lang: "en" | "zh-Hans" = system;
let catalogue: Record<Key, string> = lang === "zh-Hans" ? zh : en;

/// Takes the language the owner chose (`en`, `zh-Hans` or `system`); the page draws again under a new key where it moves.
export function setLanguage(choice: string): void {
  lang = choice === "en" || choice === "zh-Hans" ? choice : system;
  catalogue = lang === "zh-Hans" ? zh : en;
  document.documentElement.lang = lang;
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

/// An agent as the window says it, from the one provider entry (its `agents.provider.` entry): its id never reaches a sentence. An agent with no entry stands as its id.
function agentName(agent: string): string {
  return (catalogue as Record<string, string | undefined>)[`agents.provider.${agent}`] ?? agent;
}

/// A catalogue key with its arguments: `{name}` in the sentence is replaced by the argument of that name.
export function ui(key: Key, args: Record<string, string> = {}, parts: Record<string, Words> = {}, times: Record<string, string> = {}): string {
  const sentence = catalogue[key] ?? key;   // a key a unit sent that no catalogue holds shows as itself
  // One pass, as the core's lexicon: a place takes its part said in its own sentence (with its own parts, one level down: an actor's role), else its time in local time, else its argument; what was
  // put in is never read for places again. In Chinese a value joins its sentence as a sentence written whole would hold it ("在 inkwell 始终允许", "在主仓库").
  const pieces = sentence.split(/(\{\w+\})/).map((piece, i) => {
    const name = piece.slice(1, -1);
    return i % 2 === 0 ? piece : parts[name] ? ui(parts[name].key, parts[name].args, parts[name].parts, parts[name].times) : times[name] ? instant(times[name]) : name === "agent" && args[name] ? agentName(args[name]) : args[name]?.replaceAll("\u001F", ui("list.separator")) ?? piece;
  });
  return lang === "zh-Hans" ? pieces.reduce(join, "") : pieces.join("");
}

export function say(words: Words): string {
  return ui(words.key, words.args, words.parts, words.times);
}

/// A row's text: authored content as written, chrome as its words.
export function show(text: Text): string {
  return text.authored ?? (text.words ? say(text.words) : "");
}

/// The count a section states about itself: an argument the core put in its words, which the page only draws.
export function counted(text: Text): string {
  return text.words?.args?.count ?? "";
}

export function number(value: number): string {
  return new Intl.NumberFormat(lang).format(value);
}

/// A time for a list: the clock when it is today, else the day with the clock ("Dec 8, 10:00 PM"), as the language writes them. Reading the clock to format is the core's; a wait is never judged by it.
export function short(iso: string): string {
  const at = new Date(iso);
  const today = at.toDateString() === new Date().toDateString();
  return new Intl.DateTimeFormat(lang, today ? { timeStyle: "short" } : { month: "short", day: "numeric", hour: "numeric", minute: "2-digit" }).format(at);
}

export function instant(iso: string): string {
  return new Intl.DateTimeFormat(lang, { dateStyle: "medium", timeStyle: "short" }).format(new Date(iso));
}
