import { base64 } from "@daoris/documents";
import type { KeptFile } from "../gen/views.ts";
import type { Actions } from "./press.ts";

// One message to the host holds this much of a file without holding up what else is said meanwhile.
const part = 3 << 20;

/// Has Daoris keep a file exactly as it is, whatever it holds, and tells where. A large one goes in parts. `wanted` is asked before each, so a file the
/// person took away again goes no further.
export async function keep(actions: Actions, name: string, file: Blob, wanted: () => boolean): Promise<KeptFile> {
  const upload = crypto.randomUUID();
  for (let offset = 0; ; offset += part) {
    const data = base64(new Uint8Array(await file.slice(offset, offset + part).arrayBuffer()));
    if (!wanted()) throw new Error("not wanted");
    const { kept, refusal } = await actions.query("attachments", 0, "keep", { upload, name, offset, total: file.size, data });
    if (kept) return kept;
    if (refusal || offset + part >= file.size) throw new Error(refusal?.text ?? refusal?.words.key ?? "not kept");
  }
}
