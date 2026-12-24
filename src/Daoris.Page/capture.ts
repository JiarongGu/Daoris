// The gallery's captures: each fixture in each frame at the frame's size, pictured once the page says it is drawn, under reduced motion so a picture is the still end
// of every motion, then put through its check (`headless.ts`).
// `node src/Daoris.Page/capture.ts [--to <name>] [id...]` writes `_fixtures/gallery/<name>/<id>/<frame>.png` (`captures` unless named, so a slice can keep `before` beside
// `after`), every fixture unless ids are named; a name that is not one folder, or an id the gallery does not hold, is refused.
import { join, relative } from "node:path";
import { parseArgs } from "node:util";
import { buildGallery, scratch, visit } from "./headless.ts";
import { frames, states as known } from "./src/gallery/frames.ts";

const { values, positionals } = parseArgs({ allowPositionals: true, options: { to: { type: "string", default: "captures" } } });
const unknown = positionals.filter((id) => !known.includes(id));
if (!/^[\w-]+$/.test(values.to) || unknown.length > 0) {
  console.log(unknown.length > 0 ? `no fixture is called ${unknown.join(", ")}; the gallery holds ${known.join(", ")}` : `--to names one folder under _fixtures/gallery (letters, digits, - and _)`);
  process.exit(2);
}
const out = join(scratch, values.to);
const shots = (positionals.length > 0 ? positionals : known).flatMap((id) => frames.map((frame) => ({ id, frame, file: join(out, id, `${frame.name}.png`) })));

const halt = new AbortController();
let interrupted = false;
process.on("SIGINT", () => { interrupted = true; halt.abort(new Error("interrupted")); });
try {
  const { missed, unfinished, ended, left } = await visit(await buildGallery(), shots, { halt });
  for (const { shot, why } of missed) console.log(`not captured: ${shot.id} ${shot.frame.name}: ${why}`);
  if (ended) console.log(`not captured: the run: ${ended}; ${unfinished.length} frames were left`);
  if (left) console.log(`left the run folder ${left}`);
  const taken = shots.length - missed.length - unfinished.length;
  console.log(`gallery: ${taken} of ${shots.length} pictures in ${relative(process.cwd(), out) || "."}`);
  process.exitCode = interrupted ? 130 : taken === shots.length && !ended ? 0 : 1;
} catch (fault) {
  console.log(`not captured: the run: ${(fault as Error).message}`);
  process.exitCode = 1;
}
process.exit();
