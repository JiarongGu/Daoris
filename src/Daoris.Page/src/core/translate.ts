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

/// A catalogue key with its arguments: `{name}` in the sentence is replaced by the argument of that name.
export function ui(key: Key, args: Record<string, string> = {}, parts: Record<string, Words> = {}): string {
  const sentence = catalogue[key] ?? key;   // a key a unit sent that no catalogue holds shows as itself
  // One pass, as the core's lexicon: a place takes its part said in its own sentence (with its own parts, one level down: an actor's role), else its argument; what was
  // put in is never read for places again.
  return sentence.replace(/\{(\w+)\}/g, (whole, name: string) => parts[name] ? ui(parts[name].key, parts[name].args, parts[name].parts) : args[name] ?? whole);
}

export function say(words: Words): string {
  return ui(words.key, words.args, words.parts);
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

/// A time for a list: the clock when it is today, else the day, as the language writes them. Reading the clock to format is the core's; a wait is never judged by it.
export function short(iso: string): string {
  const at = new Date(iso);
  const today = at.toDateString() === new Date().toDateString();
  return new Intl.DateTimeFormat(lang, today ? { timeStyle: "short" } : { month: "short", day: "numeric" }).format(at);
}

export function instant(iso: string): string {
  return new Intl.DateTimeFormat(lang, { dateStyle: "medium", timeStyle: "short" }).format(new Date(iso));
}
