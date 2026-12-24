/// What an act was asked to do, as its named values, when its input is one set of them. Every value is there. Anything else is shown as it was written.
export function named(input: string): [name: string, value: string][] | undefined {
  if (!/^\s*\{/.test(input)) return;
  try {
    const values = Object.entries(JSON.parse(input) as object);
    return values.length ? values.map(([name, value]) => [name, typeof value === "string" ? value : JSON.stringify(value, undefined, 2)]) : undefined;
  } catch {
    return undefined;
  }
}

/// Whether a value needs an area of its own, which scrolls, instead of a line beside its name.
export const tall = (value: string) => value.length > 400 || value.split("\n").length > 6;
