import { ClipboardAccess } from "@shenora/react";

/// Puts words on the clipboard, the browser's way first and the shell's where the page may not. False when neither took them.
export async function copy(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    try {
      await new ClipboardAccess().write({ text });
      return true;
    } catch { return false; }
  }
}

export async function readClipboard() {
  try {
    return await navigator.clipboard.readText();
  } catch {
    try {
      return (await new ClipboardAccess().read()).text;
    } catch { return undefined; }
  }
}
