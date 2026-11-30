// The doctrine's records: the canon, the manifest, the lock, and the plans and reports the commands share.

/** One file of the canon, and where it lands: `target` is its identity in the lock and under `.claude/`. */
export interface CanonFile {
  pack: string;
  /** Relative to the canon's root. */
  source: string;
  /** `rules/…`, `knowledge/…` or `skills/…`. */
  target: string;
}

export interface Pack {
  name: string;
  description: string;
  files: CanonFile[];
}

export interface Canon {
  version: string;
  root: string;
  packs: Map<string, Pack>;
}

/** A file this repository keeps its own text of, and the canon file's digest the keep was judged against. */
export interface Keep {
  reason: string;
  canon: string;
}

export interface KeepState extends Keep {
  target: string;
  /** The canon file's digest now, or null where it is unread. */
  now: string | null;
  /** The canon's file moved since the keep was judged. */
  reopened: boolean;
  /** A core file kept with no text here, which sync refuses. */
  absentCore: boolean;
}

export interface DeclaredDocument {
  role: string;
  path: string | null;
  words: number | null;
  bytes: number | null;
  fails: boolean;
}

export interface Manifest {
  /** `daoris@<canon version>`: the package the canon ships in. */
  source: string;
  packs: string[];
  coreBudget: { words: number; fails: boolean };
  kept?: Record<string, Keep>;
  documents: DeclaredDocument[];
}

export interface LockEntry {
  pack: string;
  source: string;
  target: string;
  canonVersion: string;
  /** What was written: the whole file, or for a rule in the region its body alone. */
  sha256: string;
  /** The file whose region holds the rule; absent for a file of its own. */
  in?: string;
}

export interface Lock {
  version?: number;
  canonVersion: string;
  canonDigest: string;
  source: string;
  entries: LockEntry[];
  /** The generated index of knowledge and skills. */
  index: string;
}

export type LockLike = { entries: readonly Pick<LockEntry, 'target'>[] };

export interface LinkProblem {
  path: string;
  kind: 'link' | 'text' | 'file';
}

export interface DocumentLinkProblem extends LinkProblem {
  role: string;
  declared: string;
}

export interface IndexPlan {
  path: string;
  content: string;
  state: 'create' | 'update' | 'unchanged';
  /** The file is this repository's own, and is not what would be written. */
  collision: boolean;
}

export interface PlannedWrite extends CanonFile {
  content: string;
  sha256: string;
  state: 'create' | 'update' | 'unchanged';
  /** The file whose region holds this rule. */
  in?: string;
  /** A rule's frontmatter, which a region's body no longer carries. */
  meta?: Record<string, string>;
  /** A kept file: the lock entry carried unchanged, nothing written. */
  kept?: LockEntry;
}

export interface SyncPlan {
  writes: PlannedWrite[];
  deletes: string[];
  /** The deletes whose rules lived in the region, so no file is removed for them. */
  leavesRegion: string[];
  /** Vendored files edited here. */
  drifted: string[];
  /** Files of this repository's own where the canon writes. */
  collisions: string[];
  /** Files retired upstream but edited here. */
  editedRetirements: string[];
  kept: KeepState[];
  keepsDropped: string[];
  index: IndexPlan;
  links: LinkProblem[];
  documents: { links: DocumentLinkProblem[]; missing: { role: string; path: string }[] };
  /** `CLAUDE.md`, when it hides the brief from Claude Code. */
  hiddenBrief: string | null;
}

export interface DriftReport {
  drifted: string[];
  missing: string[];
  stalePacks: string[];
  coreWords: number;
  overBudget: boolean;
  index: string;
  indexStale: boolean;
  /** The region's places list or index pointer differs from the manifest's documents. */
  rosterStale: boolean;
  kept: { target: string; reason: string }[];
  links: LinkProblem[];
  /** `CLAUDE.md`, when it hides the brief from Claude Code. */
  hiddenBrief: string | null;
  agentsBytes: number;
  agentsOwnBytes: number;
  agentsRegionBytes: number;
  agentsLargestRules: { name: string; bytes: number }[];
  withoutFrontmatter: number;
  documentsMissing: { role: string; path: string }[];
  documentLinks: DocumentLinkProblem[];
  documentsOver: { label: string; measured: number; ceiling: number; unit: 'words' | 'bytes'; fails: boolean }[];
  recordsUndeclared: string[];
  /** Nothing failed: the facts hold and no failing ceiling is over. */
  ok: boolean;
  factsOk: boolean;
  sizeFails: boolean;
}

export interface CanonNote {
  version: string;
  body: string;
}

export interface Twin {
  local: string;
  canonical: string;
  score: number;
}
