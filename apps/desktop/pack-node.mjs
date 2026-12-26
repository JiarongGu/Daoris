// Puts the Node that packs the window beside the host, with its licence. electron-builder takes a file from outside only by a path
// relative to this folder, and Node may be on another drive.
import { copyFileSync } from "node:fs";
import { dirname, join } from "node:path";

export default function packNode({ appOutDir }) {
  const host = join(appOutDir, "resources", "host");
  copyFileSync(process.execPath, join(host, "node.exe"));
  copyFileSync(join(dirname(process.execPath), "LICENSE"), join(host, "licenses", "node.txt"));
}
