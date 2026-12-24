import type { BoardImpact, Dependency, Row } from "../gen/views.ts";
import { at, row } from "./row.ts";

// What the Map read of three repositories: one it analysed, one it depends on and one still waiting.
const fresh = { key: "map.fresh" };
const location = { repo: "garden", path: "package.json", line: 8, source: "npm", freshness: fresh, commit: "a12b345", blob: "ab7819f" };
const coverage = { repo: "garden", analysed: true, excluded: 4, notes: [], readers: { npm: 1 }, unreadable: [], unread: { ".ts": 5 }, at, commit: location.commit };
const list = { kinds: ["package", "api"], providers: ["seeds"], unmatched: [], ambiguous: [], uses: [], usedBy: [], page: 0, pages: 1 };
const edge = (id: string): Dependency => ({ id, edge: { consumer: "garden", provider: "seeds", surface: { kind: "package", key: "npm/seed-kit" } },
  consumed: [location], provided: [{ ...location, repo: "seeds", line: 2, commit: "cef243d" }], freshness: fresh, rung: { key: "map.pinned" }, locationPage: 0, locationPages: 1,
  history: [{ author: { key: "views.entry.message" }, action: { key: "map.pin" }, reason: "keep {raw}" }] });

export const impacted = (): BoardImpact => ({ affected: ["garden", "seeds"], coverage: { ...coverage }, status: { key: "map.analysed" }, page: 0, pages: 1,
  edges: [edge("map/edge")] });

export const mapped = (): Row[] => [
  row("map", "map", { children: ["map/garden", "map/seeds", "map/tools"] }),
  row("map/garden", "repository", { text: "garden", acts: ["refresh", "add"], state: { key: "map.analysed" },
    dependencies: { ...list, coverage, uses: ["map/edge"], unmatched: [{ surface: { kind: "package", key: "npm/rain" }, location, candidates: [] }] } }),
  row("map/edge", "dependency", { text: "seeds", acts: ["reject", "restore"], dependency: edge("map/edge") }),
  row("map/seeds", "repository", { text: "seeds", state: { key: "map.analysed" }, acts: ["refresh"],
    dependencies: { ...list, coverage: { ...coverage, repo: "seeds", commit: "cef243d" }, usedBy: ["map/reverse"] } }),
  row("map/tools", "repository", { text: "tools", state: { key: "map.pending" }, acts: ["refresh"],
    dependencies: { ...list, coverage: { ...coverage, repo: "tools", analysed: false, readers: {}, excluded: 0, unread: {}, at: undefined, commit: undefined } } }),
  row("map/reverse", "dependency", { text: "garden", acts: ["reject", "restore"], dependency: edge("map/reverse") }),
];
