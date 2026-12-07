import "../tokens.css";
import "../base.css";
import "./gallery.css";
import { configureBridge } from "@shenora/react";
import type { ComponentType } from "react";
import { createRoot } from "react-dom/client";
import type { Row, SnapshotMsg } from "../gen/contract.ts";
import { setLanguage } from "../core/translate.ts";
import { ViewsProvider } from "../core/views.tsx";
import { fixtureId, frameAddress, frames, height } from "./frames.ts";

/// A fixture: the piece in its variants and states, and the rows it reads, as the C# contract sends them.
type Fixture = { Fixture: ComponentType; rows?: Row[] };

const fixtures = new Map(Object.entries(import.meta.glob<Fixture>("../**/*.fixture.tsx")).map(([file, load]) => [fixtureId(file), load]));
const query = new URLSearchParams(location.search);
const id = query.get("id");
const root = createRoot(document.getElementById("root")!);

/// Every fixture, each opening its frames.
function Index() {
  return (
    <main className="gallery">
      <h1>Gallery</h1>
      <ul>{[...fixtures.keys()].sort().map((id) => <li key={id}><a href={`?id=${id}`}>{id}</a></li>)}</ul>
    </main>
  );
}

/// One fixture in each frame: light and dark, English and Chinese, and narrow.
function Frames({ id }: { id: string }) {
  return (
    <main className="gallery">
      <h1><a href="?">Gallery</a> / {id}</h1>
      {frames.map((frame) => <iframe key={frame.name} title={frame.name} src={frameAddress(id, frame)} width={frame.width} height={height} />)}
    </main>
  );
}

/// One frame: the theme and the language on the root, as the window sets them, and the fixture's rows answered through the bridge's fallback, so `useRow` reads them as it
/// reads the host's.
async function draw(id: string, theme: string, lang: string) {
  const load = fixtures.get(id);
  if (!load) { root.render(<p>No fixture is called {id}.</p>); return; }
  const { Fixture, rows = [] } = await load();
  document.documentElement.dataset.theme = theme;
  setLanguage(lang);
  configureBridge({ fallback: (request) => (request.type === "OPEN" ? ({ place: "gallery", seq: 1, rows } satisfies SnapshotMsg) : {}) });
  root.render(<ViewsProvider place="gallery"><div className="gallery-frame"><Fixture /></div></ViewsProvider>);
}

const theme = query.get("theme"), lang = query.get("lang");
if (!id) root.render(<Index />);
else if (!theme || !lang) root.render(<Frames id={id} />);
else void draw(id, theme, lang);
