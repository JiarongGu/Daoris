// Generated from Daoris.Views by Daoris.Views.Generator. Do not edit.

export interface OpenRequest {
  anchor?: string;
  pages?: Record<string, number>;
  place: string;
  tail?: number;
}

export interface OpenReply {
  refusal?: Refusal;
  snapshot?: SnapshotMsg;
  status: WindowStatus;
}

export interface WindowChange {
  change: ChangeMsg;
  stream: number;
}

export interface ContextRequest {
  session: string;
}

export interface ContextReply {
  entries: ContextEntry[];
  fill: number;
  limit?: number;
  refusal?: Refusal;
  waiting: ContextEntry[];
}

export interface PressRequest {
  operationId: string;
  payload?: unknown;
  row: string;
  verb: string;
  version: number;
}

export interface PressReply {
  casting?: CastVerdict[];
  disk?: CopyUsage;
  folder?: string;
  history?: BoardPage;
  impact?: DraftImpact;
  inForce?: boolean;
  index?: PaneIndex;
  inherited?: InheritedChecks;
  load?: MachineView;
  outcome?: Words;
  page?: CopyPage;
  preview?: RolePreview;
  readAt?: string;
  refusal?: Refusal;
  retryable: boolean;
  sequence?: number;
  session?: string;
  settings?: SettingsView;
  taskId?: string;
  warning?: Words;
}

export interface Refusal {
  text?: string;
  words: Words;
}

export interface SnapshotMsg {
  place: string;
  rows: Row[];
  seq: number;
}

export interface WindowStatus {
  asks: Permission[];
  ready: boolean;
  restart?: RestartNotice;
  revision: number;
  stream: number;
}

export interface ChangeMsg {
  remove: Gone[];
  seq: number;
  upsert: Row[];
}

export interface ContextEntry {
  author?: string;
  n: number;
  reference?: number;
  seat?: string;
  size: number;
  source: string;
  state?: Words;
  text: string;
  words: Words;
}

export interface CastVerdict {
  account?: string;
  canSave: boolean;
  discovered: boolean;
  models: ModelChoice[];
  problem?: string;
  saveProblem?: string;
  scopedPhases?: Record<string, AccountPhase>;
}

export interface CopyUsage {
  budget: number;
  bytes: number;
  returns: CopyReturn[];
}

export interface BoardPage {
  counts?: BoardCounts;
  cursor?: string;
  entries: BoardEvent[];
  start: string;
}

export interface DraftImpact {
  affected: string[];
  coverage: Words;
  failure?: string;
}

export interface PaneIndex {
  artifacts: SessionArtifact[];
  next?: number;
  stamp: string;
  steps: PlanStep[];
  tasks: PlanTask[];
}

export interface InheritedChecks {
  checks: Check[];
  head: string;
}

export interface MachineView {
  at: string;
  available: number;
  headroom: Cost;
  idle: number;
  places: AdmissionPlace[];
  processors: number;
  programs: ProgramReading[];
  total: number;
}

export interface Words {
  args?: Record<string, string>;
  key: string;
}

export interface CopyPage {
  base?: string;
  bytes?: number;
  candidate?: string;
  destination?: string;
  head?: string;
  image?: string;
  issue?: string;
  items?: CopyItem[];
  modified?: string;
  next?: number;
  reason?: string;
  stamp?: string;
  text?: string;
}

export interface RolePreview {
  askSeconds: number;
  asking: string[];
  cast: Cast;
  compaction?: CompactionSettings;
  doors: string[];
  harness: Words;
  missing?: Words;
  next: Cast[];
  origins: Record<string, SettingValue>;
  pinned: boolean;
  plugins: InstalledPlugin[];
  queues: string[];
  rules: RoleRule[];
  steps: Words[];
}

export interface SettingsView {
  activeHash: string;
  casts: RoleCast[];
  excluded: SettingValue[];
  general: GeneralSettings;
  hash: string;
  permissions?: RolePermissions;
  problems: Record<string, string>;
  repairAtSource: boolean;
  revision: string;
  scopes: ScopeGroup[];
  selected: ScopeChoice;
  settings: ResolvedSetting[];
  text: string;
  workspace?: string;
  workspaces: string[];
}

export interface Row {
  acts: string[];
  at: string;
  attemptAt?: Words;
  children: string[];
  dependencies?: Dependencies;
  dependency?: Dependency;
  detail?: Words;
  evidence: Evidence;
  folder?: string;
  groupBy?: string;
  id: string;
  kind: string;
  latest?: string;
  limit?: Waiting;
  missingReset?: Words;
  navigation?: SessionNavigation;
  panel?: Panel;
  providers?: ProviderView[];
  queue?: PendingInput[];
  quiet?: string;
  receipt?: PermissionReceipt;
  repository?: Repository;
  section?: SessionSection;
  since: string;
  state?: Words;
  task?: BoardTask;
  terminal?: TerminalView;
  text?: string;
  title?: Words;
  until?: string;
  usage?: UsageDay;
  version: number;
  wait?: Words;
  words: Words;
}

export interface Permission {
  action: Words;
  askedAt?: string;
  choices: Words[];
  deadline?: string;
  declarations?: Record<string, Declaration>;
  deliversRefusalReason: boolean;
  doors: string[];
  earlier?: Record<string, Declaration>;
  gate?: number;
  held?: number;
  input?: string;
  kind: string;
  prompt?: Words;
  role?: string;
  seq: number;
  session?: string;
  subject: string;
  version: number;
}

export interface RestartNotice {
  previous?: RestartNotice[];
  revision: number;
  text: string;
}

export interface Gone {
  id: string;
  version: number;
}

export interface ModelChoice {
  name: string;
  unavailable?: string;
}

export type AccountPhase = "unchecked" | "signedOut" | "signingIn" | "signedIn" | "expired" | "limited" | "noSignIn";

export interface CopyReturn {
  atRisk: string[];
  id: string;
  pending?: string;
  save?: string;
}

export interface BoardCounts {
  causes: Record<string, number>;
  seats: Record<string, number>;
  total: number;
}

export interface BoardEvent {
  at: string;
  author?: Words;
  checks?: BoardCheck[];
  claim?: number;
  fix?: FixAttempt;
  landing?: BoardLanding;
  note?: BoardNote;
  outcome?: Words;
  pin?: TaskPin;
  result?: BoardResult;
  seq: number;
  session?: string;
  state: Words;
  stepIn?: BoardStepIn;
  waitingFor?: BoardBlocker[];
}

export interface SessionArtifact {
  at: string;
  blob?: string;
  kept?: string;
  kind: string;
  line?: number;
  notKept?: string;
  path?: string;
  seq: number;
  text?: string;
  turn: number;
}

export interface PlanStep {
  status?: string;
  text: string;
}

export interface PlanTask {
  blockers: BoardBlocker[];
  depth: number;
  id: string;
  state: Words;
  title: string;
  version: number;
}

export interface Check {
  minutes: number;
  name: string;
  role?: string;
  run?: string;
  scope?: string;
}

export interface Cost {
  memory: number;
  processors: number;
}

export interface AdmissionPlace {
  estimate: Cost;
  groups: string[];
  key: string;
  kind: string;
  repository: string;
  reserved?: Cost;
  session: string;
  state: Words;
}

export interface ProgramReading {
  code?: number;
  end?: string;
  ended?: string;
  pid: number;
  program: string;
  started: string;
  tree: string;
}

export interface CopyItem {
  bytes?: number;
  folder: boolean;
  path: string;
  untracked: boolean;
}

export interface Cast {
  account?: string;
  effort?: string;
  model?: string;
  provider?: string;
}

export interface CompactionSettings {
  cast?: Cast;
  retain?: number;
  threshold?: number;
}

export interface SettingValue {
  file: string;
  path: string;
  value?: string;
}

export interface InstalledPlugin {
  name: string;
  source: string;
  tools: PluginTool[];
}

export interface RoleRule {
  kind: string;
  permission: Words;
  source: string;
}

export interface RoleCast {
  cast: Cast;
  next: Cast[];
  role?: string;
}

export interface GeneralSettings {
  language: string;
  layout: string;
  notifications: boolean;
  theme: string;
}

export interface RolePermissions {
  companion: string;
  doors: PermissionDoor[];
  request?: PermissionDecision;
  role: string;
}

export interface ScopeGroup {
  canCreate: boolean;
  choices: ScopeChoice[];
  kind: ScopeKind;
}

export interface ScopeChoice {
  file: string;
  grants: boolean;
  id: string;
  kind: ScopeKind;
  name?: string;
}

export interface ResolvedSetting {
  additive: boolean;
  choices?: string[];
  declarations: SettingDeclaration[];
  effective: SettingValue;
  json?: string;
  key: string;
  modified: boolean;
  path?: string[];
}

export interface Dependencies {
  ambiguous: Unresolved[];
  coverage: Covered;
  kinds: string[];
  page: number;
  pages: number;
  providers: string[];
  unmatched: Unresolved[];
  usedBy: string[];
  uses: string[];
}

export interface Dependency {
  consumed: Location[];
  edge: EdgeKey;
  freshness: Words;
  history: Decision[];
  id: string;
  locationPage: number;
  locationPages: number;
  provided: Location[];
  rung: Words;
}

export interface Evidence {
  action?: Words;
  answer?: Answered;
  attempt?: Opened;
  attemptNumber?: number;
  caught?: Words;
  cause?: Words;
  child?: string;
  close?: Closed;
  compaction?: Compacted;
  delivery?: Words;
  diagnostic?: Malformed;
  end?: TurnEnded;
  endReason?: Words;
  entry?: Entry;
  exit?: RunClosed;
  exitReason?: Words;
  fill?: Filled;
  givenHash?: string;
  hit?: Limited;
  how?: Words;
  intent?: ActIntended;
  intentSeq?: number;
  interruptedBy?: Words;
  launches?: string[];
  missingProvider?: Words;
  missingRequest?: Words;
  move?: Moved;
  moveReason?: Words;
  offeredTo?: number;
  opening?: RunOpened;
  policy?: LimitChanged;
  profileHash?: string;
  question?: number;
  ran?: Ran;
  re?: number;
  reading?: AccountUsed;
  request?: Requested;
  requested?: Cast;
  resolved?: Cast;
  run?: number;
  seq: number;
  steps?: Words[];
  trim?: Trimmed;
  trimStep?: Words;
  turn?: TurnStarted;
  usage?: Usage;
  waitReason?: Words;
  waiting?: Waiting;
  why?: string;
}

export interface Waiting {
  account?: string;
  accountId?: string;
  attempt: number;
  next: string;
  onReset?: Moved;
  probe: boolean;
  provider?: string;
  reason: string;
  session: string;
  until?: string;
}

export interface SessionNavigation {
  archived: boolean;
  completed?: number;
  group?: string;
  marked?: number;
  muted: boolean;
  name?: string;
  pinned: boolean;
  position: number;
  seen: number;
  unread: boolean;
}

export interface Panel {
  file?: string;
  place?: string;
  target?: string;
  text: string;
  title: string;
}

export interface ProviderView {
  accounts: AccountView[];
  homeVariable?: string;
  ignoreCase: boolean;
  problem?: Words;
  provider: string;
  reported: ReportedAccount[];
  sharedResets: SharedReset[];
  variables: string[];
}

export interface PendingInput {
  author: Words;
  number: number;
  state: Words;
  text: string;
}

export interface PermissionReceipt {
  answeredAt?: string;
  author?: Words;
  card: Permission;
  choice?: Words;
  decidedAt?: string;
  endedAt?: string;
  grant?: Words;
  grantedAt?: string;
  late?: number;
  outcome: Words;
  retained: RetainedGrant[];
  revocations: Revocation[];
  text?: string;
  word?: string;
}

export interface Repository {
  folder: string;
  line: string;
  name: string;
  workspace?: string;
}

export type SessionSection = "needsYou" | "active" | "earlier";

export interface BoardTask {
  affected: string[];
  after?: Words;
  answers?: string;
  blockers: BoardBlocker[];
  bookmark?: HistoryBookmark;
  branch: string;
  brief: string;
  coverage: Words;
  coverageFailure?: string;
  fix?: FixAttempt;
  folder: string;
  hold?: Words;
  holder?: string;
  impact?: BoardImpact;
  landings?: BoardLanding[];
  lessons: BoardLesson[];
  materials: BoardMaterial[];
  noteCount: number;
  notes: BoardNote[];
  outcome?: Words;
  passed: number;
  pin?: TaskPin;
  predecessor?: string;
  previous?: TaskPin;
  proposal?: string;
  repository: string;
  requirements?: BoardCheck[];
  result?: BoardResult;
  retrospective?: Words;
  retrospectives: string[];
  revision: number;
  role: string;
  source?: string;
  steering: Steer[];
  targets: string[];
  workspace?: string;
}

export interface TerminalView {
  argv: string[];
  operation: string;
  problem?: string;
  truncated: boolean;
}

export interface UsageDay {
  account?: string;
  day: string;
  input?: number;
  model?: string;
  output?: number;
  provider: string;
  readings: TurnReading[];
  repository?: string;
  role: string;
}

export interface Declaration {
  is: DoorIs;
  kind: string;
}

export interface BoardCheck {
  carried?: Words;
  commit: string;
  name: string;
  output?: string;
  reason?: string;
  review?: BoardReview;
  role?: string;
  round: number;
  run?: string;
  scope?: string;
  state: Words;
  tree: string;
}

export interface FixAttempt {
  before: TaskPin;
  checks: Check[];
  session?: string;
  submitted?: TaskPin;
}

export interface BoardLanding {
  commit: string;
  head: string;
  line: string;
  paths: string[];
  proof?: Words;
  reason?: string;
  state: Words;
  tree?: string;
}

export interface BoardNote {
  action?: Words;
  author: Words;
  text: string;
}

export interface TaskPin {
  command?: string;
  commit: string;
  head: string;
  hold?: string;
  merged: boolean;
  seq: number;
  tree: string;
}

export interface BoardResult {
  changes: number;
  findings?: string;
  reader?: BoardReader;
  reading: boolean;
  text: string;
  verdict?: Words;
  writer: string;
}

export interface BoardStepIn {
  cause: Words;
  text?: string;
  verb: Words;
}

export interface BoardBlocker {
  next?: string;
  target?: string;
  text?: string;
  words: Words;
}

export interface PluginTool {
  description: string;
  name: string;
  permission: Words;
  schema: string;
}

export interface PermissionDoor {
  cell: Cell;
  constraint: boolean;
  decision?: PermissionDecision;
  declaration: Declaration;
  description?: string;
  input?: string;
  name: string;
  source: Origin;
}

export interface PermissionDecision {
  by: DecidingRule[];
  kind: string;
  lacking: boolean;
  restricted: boolean;
  verdict: Cell;
}

export type ScopeKind = "person" | "workspace" | "repository" | "room";

export interface SettingDeclaration {
  effect: Contribution;
  source: SettingValue;
}

export interface Unresolved {
  candidates: string[];
  location: Location;
  surface: Surface;
}

export interface Covered {
  analysed: boolean;
  at?: string;
  commit?: string;
  excluded: number;
  failure?: string;
  notes: FileIssue[];
  readers: Record<string, number>;
  repo: string;
  unread: Record<string, number>;
  unreadable: FileIssue[];
}

export interface Location {
  blob: string;
  commit: string;
  freshness: Words;
  line: number;
  path: string;
  repo: string;
  source: string;
}

export interface EdgeKey {
  consumer: string;
  provider: string;
  surface: Surface;
}

export interface Decision {
  action: Words;
  author: Words;
  reason: string;
}

export interface Answered {
  end: string;
  input: Entry;
  question: number;
  session: string;
}

export interface Opened {
  asked?: Cast;
  attempt: number;
  consumer: number;
  fallback: boolean;
  hashes?: AttemptHashes;
  place: Place;
  resolved?: Cast;
  reviseOnce?: boolean;
  role: string;
  serves: boolean;
  session: string;
}

export interface Closed {
  failed?: string;
  reader?: ReaderCompletion;
  result?: string;
  session: string;
}

export interface Compacted {
  run: number;
  session: string;
  turn: number;
}

export interface Malformed {
  raw: string;
  run: number;
  session: string;
  turn: number;
}

export interface TurnEnded {
  detail?: string;
  interruptedBy?: InterruptSource;
  limitedAt?: string;
  questionEnded?: boolean;
  ran?: Ran;
  reason: string;
  run: number;
  session: string;
  turn: number;
}

export interface Entry {
  act?: ActId;
  blob?: string;
  call?: Call;
  from?: string;
  kept?: string;
  kind: string;
  n: number;
  notKept?: string;
  operationId?: string;
  pinned: boolean;
  reference?: number;
  seat?: string;
  text: string;
  tokens?: number;
}

export interface RunClosed {
  cause: RunCause;
  exit?: number;
  lastLines?: string[];
  reason: string;
  run: number;
  runtimeReason: boolean;
  session: string;
}

export interface Filled {
  live: Fill;
  run: number;
  session: string;
}

export interface Limited {
  account?: string;
  resets?: string;
  run: number;
  session: string;
}

export interface ActIntended {
  act: ActId;
  caught: Catch;
  class: ActClass;
  door?: string;
  files?: FileLocation[];
  input: string;
  session: string;
}

export interface Moved {
  back?: string;
  byAgent?: boolean;
  byPerson?: boolean;
  except: string[];
  from: Cast;
  pinned: boolean;
  session: string;
  to: Cast;
  why: LimitStep;
}

export interface RunOpened {
  accountId?: string;
  cast: Cast;
  fill: number;
  how: Opening;
  limit?: number;
  mark?: string;
  next?: number;
  pinned: boolean;
  provider: string;
  run: number;
  seeded: boolean;
  seeding: Seeding;
  sent: EntrySpan[];
  session: string;
  summary?: Pressure;
  tree?: string;
  window: EntrySpan[];
}

export interface LimitChanged {
  onLimit: LimitStep[];
  session: string;
}

export interface Ran {
  account?: string;
  effort?: string;
  family?: string;
  model?: string;
  provider: string;
}

export interface AccountUsed {
  account?: string;
  quota: Quota;
  run: number;
  session: string;
}

export interface Requested {
  asked?: Cast;
  avoid: string[];
  brief: string;
  folder: string;
  folderIdentity?: string;
  lease?: string;
  lessons: Lesson[];
  onLimit?: LimitStep[];
  parent?: Parent;
  place: Place;
  previous?: string;
  readOnly: boolean;
  readerDoors: string[];
  readerMay: string[];
  role: string;
  session: string;
  task?: string;
}

export interface Trimmed {
  cast?: Cast;
  dropped: EntrySpan[];
  failed?: string;
  head?: number;
  ran?: Ran;
  run?: number;
  session: string;
  step: string;
  turn: number;
  why: Pressure;
}

export interface TurnStarted {
  input: number;
  run: number;
  session: string;
  turn: number;
}

export interface Usage {
  cost?: ReportedCost;
  input?: number;
  output?: number;
}

export interface AccountView {
  busy: boolean;
  canConnect: boolean;
  enabled: boolean;
  expires?: string;
  identity?: string;
  limit?: TurnLimit;
  models?: string[];
  name: string;
  operation?: string;
  phase: AccountPhase;
  problem?: Words;
  prompt?: SignInPrompt;
  readAt?: string;
  ready: boolean;
  usage: UsageWindow[];
}

export interface ReportedAccount {
  limit?: TurnLimit;
  name?: string;
  usage: UsageWindow[];
}

export interface SharedReset {
  accounts: ResetAccount[];
  at: string;
}

export interface RetainedGrant {
  door: string;
  reason: string;
  session: string;
}

export interface Revocation {
  at: string;
  door: string;
  seq: number;
}

export interface HistoryBookmark {
  limit?: number;
  previous?: string;
  revision: number;
  start: string;
}

export interface BoardImpact {
  affected: string[];
  coverage: Covered;
  edges: Dependency[];
  page: number;
  pages: number;
  status: Words;
}

export interface BoardLesson {
  at: string;
  audience: Words;
  author: Words;
  id: string;
  replacedBy?: string;
  replaces?: string;
  role?: string;
  sessions: string[];
  source: string;
  state: Words;
  text: string;
  why: string;
}

export interface BoardMaterial {
  name: string;
  revision: number;
  text: string;
}

export interface Steer {
  action: string;
  count: number;
  single: boolean;
}

export interface TurnReading {
  at?: string;
  cost?: ReportedCost;
  ended: string;
  input?: number;
  output?: number;
  session: string;
  turn: number;
}

export type DoorIs = "tool" | "mcp" | "plugin" | "own";

export interface BoardReview {
  effort?: string;
  fallback: boolean;
  family: string;
  findings: string;
  model: string;
  patch: string;
  provider: string;
  revision: string;
  session: string;
  verdict: Words;
}

export interface BoardReader {
  effort?: string;
  fallback: boolean;
  family?: string;
  model?: string;
  provider?: string;
  session: string;
}

export type Cell = "refused" | "ask" | "allow";

export interface Origin {
  file: string;
  path: string;
}

export interface DecidingRule {
  charter?: number;
  kind: string;
  name?: string;
  source?: Origin;
}

export type Contribution = "sets" | "removes" | "overridden" | "ignored" | "adds" | "constrains";

export interface Surface {
  key: string;
  kind: string;
}

export interface FileIssue {
  path: string;
  why: string;
}

export interface AttemptHashes {
  givenHash: string;
  profileHash: string;
  revision: string;
}

export interface Place {
  names: string[];
  repository?: string;
  room?: string;
  workspace?: string;
}

export interface ReaderCompletion {
  effort?: string;
  exit?: number;
  fallback: boolean;
  family?: string;
  handedBack: boolean;
  interrupted: boolean;
  model?: string;
  provider?: string;
  revision?: string;
  run: number;
  turn: number;
  unclean: boolean;
}

export type InterruptSource = "person" | "withdrawal";

export interface ActId {
  id: string;
  run: number;
  turn: number;
}

export interface Call {
  class: ActClass;
  door?: string;
  end?: ActEnd;
  input: string;
}

export type RunCause = "death" | "lost" | "runtime";

export interface Fill {
  model: string;
  tokens: number;
  window: number;
}

export type Catch = "decided" | "seen" | "unseen";

export type ActClass = "read" | "write" | "run" | "fetch" | "door" | "helper" | "other";

export interface FileLocation {
  line?: number;
  path: string;
}

export type LimitStep = "account" | "agent" | "wait" | "stop";

export type Opening = "cold" | "warm" | "refused";

export type Seeding = "native" | "plain";

export interface EntrySpan {
  first: number;
  last: number;
  replacement?: number;
}

export interface Pressure {
  fill: number;
  live?: number;
  next: number;
  threshold: number;
}

export interface Quota {
  blocks: boolean;
  overage?: string;
  resets?: string;
  status: string;
  utilization?: number;
  window?: string;
}

export interface Lesson {
  at: string;
  author: string;
  id: string;
  personSaid: boolean;
  replaces?: string;
  repository: string;
  role?: string;
  seat?: string;
  task: string;
  text: string;
  why: string;
  withdrawn: boolean;
  workspace?: string;
}

export interface Parent {
  act: ActId;
  session: string;
}

export interface ReportedCost {
  amount: string;
  currency: string;
}

export interface TurnLimit {
  at: string;
  resets?: string;
}

export interface SignInPrompt {
  code?: string;
  link: string;
}

export interface UsageWindow {
  at: string;
  percent: boolean;
  quota: Quota;
}

export interface ResetAccount {
  name?: string;
  turn: boolean;
  windows: (string | null)[];
}

export type ActEnd = "done" | "refused" | "cancelled";
