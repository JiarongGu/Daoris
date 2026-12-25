// Generated from Daoris.Views by Daoris.Views.Generator. Do not edit.

export interface OpenRequest {
  anchor?: string;
  held?: Step;
  machine?: boolean;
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
  cast?: Cast;
  categories?: ContextCategory[];
  compactAt?: number;
  cuts: ContextCut[];
  entries: ContextEntry[];
  expects?: Tier;
  fill: number;
  learned?: BoardLesson[];
  lessons?: Lesson[];
  limit?: number;
  measured?: number;
  ran?: Tier;
  refusal?: Refusal;
  runs: ContextRun[];
  waiting: ContextEntry[];
  window?: number;
  windowSource?: WindowSource;
}

export interface PressRequest {
  operationId: string;
  payload?: unknown;
  rejoin?: boolean;
  row: string;
  verb: string;
  version: number;
}

export interface PressReply {
  act?: ActDetail;
  casting?: CastVerdict[];
  disk?: CopyUsage;
  folder?: string;
  found?: Found;
  history?: BoardPage;
  impact?: DraftImpact;
  inForce?: boolean;
  index?: PaneIndex;
  inherited?: InheritedChecks;
  kept?: KeptFile;
  missed?: string[];
  outcome?: Words;
  packages?: PluginPackage[];
  page?: CopyPage;
  preview?: RolePreview;
  readAt?: string;
  recalled?: Recalled;
  refusal?: Refusal;
  retryable: boolean;
  sequence?: number;
  session?: string;
  settings?: SettingsView;
  taskId?: string;
  unsent?: boolean;
  warning?: Words;
}

export interface Step {
  seq: number;
  stream: number;
}

export interface Refusal {
  text?: string;
  words: Words;
}

export interface SnapshotMsg {
  gone?: string[];
  place: string;
  rows: Row[];
  seq: number;
  since?: number;
}

export interface WindowStatus {
  asks: Permission[];
  ready: boolean;
  restart?: RestartNotice;
  revision: number;
  stream: number;
}

export interface ChangeMsg {
  remove: string[];
  seq: number;
  upsert: Row[];
}

export interface Cast {
  account?: string;
  effort?: string;
  model?: string;
  provider?: string;
}

export interface ContextCategory {
  deferred: boolean;
  id?: string;
  name: string;
  tokens: number;
}

export interface ContextCut {
  entries: number;
  failed?: string;
  step: Words;
  turn: number;
}

export interface ContextEntry {
  author?: string;
  handed?: boolean;
  n: number;
  own?: string;
  part: ContextPart;
  reference?: number;
  seat?: string;
  size: number;
  sizeSource: SizeSource;
  source: string;
  standsFor?: EntrySpan[];
  state?: Words;
  text: string;
  words: Words;
}

export interface Tier {
  effort?: string;
  model?: string;
}

export interface BoardLesson {
  at: string;
  audience: Words;
  author: Words;
  companion?: string;
  id: string;
  quotes?: Quote[];
  replacedBy?: string;
  replaces?: string;
  role?: string;
  sessions: string[];
  source: string;
  state: Words;
  text: string;
  why: string;
}

export interface Lesson {
  at: string;
  author: string;
  companion?: string;
  id: string;
  personSaid: boolean;
  quotes?: Quote[];
  replaces?: string;
  repository: string;
  role?: string;
  seat?: string;
  session?: string;
  task: string;
  text: string;
  why: string;
  withdrawn: boolean;
  workspace?: string;
}

export interface ContextRun {
  brought: Brought[];
  cast: Cast;
  entries: number;
  run: number;
  sent: number;
  whole: boolean;
}

export type WindowSource = "measured" | "listed" | "card";

export interface ActDetail {
  caught: Words;
  class: Words;
  cut: boolean;
  files: FileLocation[];
  input: string;
  kept?: number;
  notKept?: string;
  output?: string;
}

export interface CastVerdict {
  account?: string;
  canSave: boolean;
  discovered: boolean;
  models: ModelChoice[];
  problem?: string;
  saveProblem?: string;
  scopedAccounts?: Record<string, ScopedAccount>;
}

export interface CopyUsage {
  budget: number;
  bytes: number;
  returns: CopyReturn[];
}

export interface Found {
  places: FoundAt[];
  total: number;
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
  artifacts: PaneArtifact[];
  materials?: PaneMaterial[];
  next?: number;
  stamp: string;
  steps: PlanStep[];
  tasks: PlanTask[];
}

export interface InheritedChecks {
  checks: Check[];
  head: string;
}

export interface KeptFile {
  bytes: number;
  name: string;
  path: string;
  reading?: string;
  shown?: string;
  type?: string;
}

export interface Words {
  args?: Record<string, string>;
  key: string;
}

export interface PluginPackage {
  author?: string;
  connectors: PluginConnector[];
  description?: string;
  format: string;
  id: string;
  installed?: string;
  problem?: string;
  skills: string[];
  title: string;
  unused: string[];
  version?: string;
}

export interface CopyPage {
  base?: string;
  bytes?: number;
  candidate?: string;
  data?: string;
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

export interface Recalled {
  left: number;
  next?: number;
  places: FoundIn[];
}

export interface SettingsView {
  activeHash: string;
  casts: RoleCast[];
  companions: Companion[];
  excluded: SettingValue[];
  general: GeneralSettings;
  hash: string;
  permissions?: RolePermissions;
  problems: Record<string, string>;
  regulars: RegularPlace[];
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
  answers?: string;
  at: string;
  attemptAt?: Words;
  branches?: BranchEnd[];
  children: string[];
  circle?: string;
  compaction?: CompactionView;
  counts?: Words[];
  delta?: Delta;
  dependencies?: Dependencies;
  dependency?: Dependency;
  detail?: Words;
  did?: Did;
  ended?: string;
  evidence: Evidence;
  exchange?: Exchange;
  extensions?: ExtensionView[];
  folded?: boolean;
  folder?: string;
  from?: BranchEnd;
  groupBy?: string;
  groups?: Grouping;
  handedAt?: HandedAt;
  id: string;
  kind: string;
  latest?: string;
  limit?: Waiting;
  machine?: MachineView;
  missingReset?: Words;
  named?: string;
  navigation?: EntryNavigation;
  outputs?: number;
  panel?: Panel;
  plugins?: PluginView[];
  providers?: ProviderView[];
  question?: string;
  queue?: PendingInput[];
  quiet?: string;
  receipt?: PermissionReceipt;
  relays?: Relayed[];
  replies?: string;
  repository?: Repository;
  retryAt?: string;
  returned?: ReturnedResult;
  seat?: string;
  seats?: ChatSeat[];
  section?: SessionSection;
  sessions?: string[];
  signal?: Signal;
  since: string;
  source?: string;
  state?: Words;
  step?: StoryStep;
  task?: BoardTask;
  terminal?: TerminalView;
  text?: string;
  title?: Words;
  to?: string[];
  trouble?: Words;
  until?: string;
  usage?: UsageDay;
  version: number;
  voice?: Voice;
  wait?: Words;
  was?: string;
  who?: string;
  within?: string;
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

export type ContextPart = "setting" | "request" | "person" | "team" | "handover" | "work" | "runtime";

export type SizeSource = "estimate" | "provider" | "provider and estimate";

export interface EntrySpan {
  first: number;
  last: number;
  replacement?: number;
}

export interface Quote {
  at: string;
  author: string;
  companion?: string;
  entry: number;
  named?: string;
  round?: number;
  seq: number;
  session: string;
  text: string;
}

export interface Brought {
  detail?: string;
  from: SetupFrom;
  name: string;
  part: SetupPart;
  path?: string;
  state?: BroughtState;
}

export interface FileLocation {
  line?: number;
  patch?: string;
  path: string;
  to?: string;
}

export interface ModelChoice {
  name: string;
  unavailable?: string;
}

export interface ScopedAccount {
  catalog?: Model[];
  phase: AccountPhase;
  ready: boolean;
}

export interface CopyReturn {
  atRisk: string[];
  id: string;
  pending?: string;
  save?: string;
}

export interface FoundAt {
  after: string;
  at: string;
  before: string;
  inside: boolean;
  match: string;
  row: string;
  words: Words;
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

export interface PaneArtifact {
  at: string;
  kept?: string;
  kind: string;
  line?: number;
  notKept?: string;
  path?: string;
  seq: number;
  source: string;
  text?: string;
  turn: number;
}

export interface PaneMaterial {
  at: string;
  file?: KeptFile;
  messageEnd?: number;
  name: string;
  revision: number;
  source: string;
  text: string;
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

export interface PluginConnector {
  name: string;
  problem?: string;
  running: number;
  runs: string;
}

export interface CopyItem {
  added?: number;
  bytes?: number;
  folder: boolean;
  path: string;
  removed?: number;
  untracked: boolean;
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

export interface FoundIn {
  lines: FoundAt[];
  place: string;
  total: number;
}

export interface RoleCast {
  cast: Cast;
  next: Cast[];
  role?: string;
}

export interface Companion {
  avatar?: string;
  id: string;
  instructions: string;
  met?: string;
  name: string;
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

export interface RegularPlace {
  people: Regular[];
  repository?: string;
  room?: string;
  workspace?: string;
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
  workspace?: string;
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

export interface BranchEnd {
  instead: boolean;
  line: string;
  place: string;
}

export interface CompactionView {
  after?: number;
  before?: number;
  failed?: string;
  stage: CompactionStage;
  state: Words;
  window?: number;
}

export interface Delta {
  added: number;
  removed: number;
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

export interface Did {
  child?: string;
  code?: string;
  does: Deed;
  excerpt?: string;
  files?: number;
  line?: number;
  path?: string;
  to?: string;
  tool?: string;
  within?: string;
}

export interface Evidence {
  answer?: Answered;
  attempt?: Opened;
  attemptNumber?: number;
  cause?: Words;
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
  intentSeq?: number;
  interruptedBy?: Words;
  lastSite?: string;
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
  reason?: Words;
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

export interface Exchange {
  after?: string;
  by: string;
  companion?: string;
  entry?: string;
  help: boolean;
  in?: string;
  line?: string;
  reply?: string;
  returned?: Enclosure[];
  role?: string;
  sent?: Enclosure[];
  to?: string;
}

export interface ExtensionView {
  layers: ExtensionLayer[];
  name: string;
  problem?: string;
  state: ExtensionState;
  version: string;
}

export interface Grouping {
  repository?: string;
  role?: string;
  room?: string;
  workspace?: string;
}

export interface HandedAt {
  back?: string;
  given?: string;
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

export interface EntryNavigation {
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
  blocks: DisplayBlock[];
  place?: string;
  summary?: string | Record<string, string>;
  target?: string;
  title: string | Record<string, string>;
  tone?: Tone;
  trouble?: string;
}

export interface PluginView {
  author?: string;
  connectors: PluginConnector[];
  description?: string;
  enabled: boolean;
  files: PluginFiles;
  folder?: string;
  format?: string;
  id: string;
  offers: PluginOffer[];
  problem?: string;
  title: string;
  unused: string[];
  version?: string;
}

export interface ProviderView {
  accounts: AccountView[];
  byCode: boolean;
  catalog?: Model[];
  homeVariable?: string;
  homes?: string;
  ignoreCase: boolean;
  problem?: Words;
  provider: string;
  reported: ReportedAccount[];
  sharedResets: SharedReset[];
  siteHome?: string;
  sites: ProgramSite[];
  variables: string[];
}

export interface PendingInput {
  acts: string[];
  author: Words;
  files?: KeptFile[];
  number: number;
  round?: number;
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
  state: PermissionState;
  text?: string;
  word?: string;
}

export interface Relayed {
  at: string;
  detail: Words;
  failed?: string;
  line: string;
  words: Words;
}

export interface Repository {
  folder: string;
  line: string;
  name: string;
  workspace?: string;
}

export interface ReturnedResult {
  task: string;
  writer: string;
}

export interface ChatSeat {
  acts: string[];
  at: string;
  companion?: string;
  detail?: Words;
  named?: string;
  role: string;
  row: string;
  section?: SessionSection;
  signal?: Signal;
  until?: string;
  who?: string;
  why?: string;
}

export type SessionSection = "needsYou" | "active" | "earlier";

export type Signal = "you" | "live" | "rest" | "ok" | "fail" | "person" | "move";

export interface StoryStep {
  draft?: number;
  materials?: BoardMaterial[];
  target?: string;
  who: Words;
}

export interface BoardTask {
  affected: string[];
  answers?: string;
  blockers: BoardBlocker[];
  bookmark?: HistoryBookmark;
  branch: string;
  brief: string;
  companion?: string;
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
  previous?: TaskPin;
  proposal?: string;
  repository: string;
  requirements?: BoardCheck[];
  result?: BoardResult;
  retrospective?: Words;
  retrospectives: string[];
  revision: number;
  role: string;
  room?: string;
  source?: string;
  steering: Steer[];
  talk?: Talk;
  targets: string[];
  workspace?: string;
}

export interface TerminalView {
  command: string;
  operation: string;
  problem?: string;
  start: number;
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

export type Voice = "person" | "agent" | "other";

export interface Declaration {
  is: DoorIs;
  kind: string;
}

export type SetupFrom = "personal" | "project";

export type SetupPart = "instructions" | "skills" | "plugins" | "mcp" | "settings";

export type BroughtState = "here" | "always" | "unchosen" | "role" | "unsupported" | "unreadable" | "failed";

export interface Model {
  defaultEffort?: string;
  description?: string;
  displayName?: string;
  efforts?: string[];
  family?: string;
  features?: string[];
  inputs?: string[];
  maxWindow?: number;
  name: string;
  window?: number;
}

export type AccountPhase = "unchecked" | "signedOut" | "signingIn" | "signedIn" | "expired" | "limited" | "noSignIn";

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
  answered?: boolean;
  changes: number;
  files?: BoardFile[];
  findings?: string;
  number: number;
  overtaken?: Words;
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

export interface Regular {
  companion: string;
  for?: string;
  role?: string;
}

export type ScopeKind = "person" | "workspace" | "repository" | "room" | "plugin";

export interface SettingDeclaration {
  effect: Contribution;
  source: SettingValue;
}

export type CompactionStage = "turn" | "limit" | "running" | "done" | "nothing" | "failed" | "stopped";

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

export type Deed = "read" | "list" | "search" | "write" | "edit" | "delete" | "move" | "run" | "fetch" | "webSearch" | "delegate" | "plan" | "other";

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
  named?: string;
  place: Place;
  resolved?: Cast;
  reviseOnce?: boolean;
  role: string;
  serves: boolean;
  session: string;
}

export interface Closed {
  failed?: string;
  files?: KeptFile[];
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
  outage?: Outage;
  questionEnded?: boolean;
  ran?: Ran;
  reason: string;
  run: number;
  session: string;
  turn: number;
}

export interface Entry {
  act?: ActId;
  author?: string;
  blob?: string;
  call?: Call;
  files?: KeptFile[];
  from?: string;
  heard?: Heard;
  keepsOpen?: boolean;
  kept?: string;
  kind: string;
  lessons?: Lesson[];
  n: number;
  notKept?: string;
  operationId?: string;
  pinned: boolean;
  reference?: number;
  revised?: boolean;
  round?: number;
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

export interface Moved {
  back?: string;
  byAgent?: boolean;
  byPerson?: boolean;
  except: string[];
  failed?: string;
  from: Cast;
  inPlace?: boolean;
  pinned: boolean;
  session: string;
  to: Cast;
  unfit?: Unfit;
  why: LimitStep;
}

export interface RunOpened {
  accountId?: string;
  brought?: Brought[];
  cast: Cast;
  expects?: Tier;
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
  site?: string;
  summary?: Pressure;
  tree?: string;
  whole?: number;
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
  circle?: string;
  colleague?: boolean;
  companion?: string;
  files?: KeptFile[];
  folder: string;
  folderIdentity?: string;
  from?: string;
  heard?: Heard;
  lease?: string;
  lessons: Lesson[];
  onLimit?: LimitStep[];
  origin?: BranchPoint;
  own?: boolean;
  parent?: Parent;
  place: Place;
  readOnly: boolean;
  readerDoors: string[];
  readerMay: string[];
  reads?: string;
  role: string;
  round?: number;
  session: string;
  sources: Source[];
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
  underway?: string;
}

export interface Usage {
  cost?: ReportedCost;
  input?: number;
  output?: number;
}

export interface Enclosure {
  name: string;
  path: string;
  revision?: number;
}

export interface ExtensionLayer {
  contract: string;
  name?: string;
  now?: LayerNow;
  saidAt?: string;
  says?: string;
}

export type ExtensionState = "running" | "failed" | "next" | "leaving" | "off";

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

export interface DisplayBlock {
  data?: unknown;
  items?: DisplayBlock[];
  kind: string;
  text?: string | Record<string, string>;
}

export type Tone = "plain" | "live" | "good" | "warn" | "bad";

export type PluginFiles = "ready" | "changed" | "failed" | "unreadable";

export interface PluginOffer {
  asks: boolean;
  connector?: string;
  door: string;
  hidden: boolean;
  hint?: string;
  summary: string;
  title: string;
}

export interface AccountView {
  busy: boolean;
  canConnect: boolean;
  catalog?: Model[];
  enabled: boolean;
  expires?: string;
  hold?: AccountHold;
  home?: string;
  identity?: string;
  limit?: TurnLimit;
  local: boolean;
  models?: string[];
  name: string;
  operation?: string;
  phase: AccountPhase;
  problem?: Words;
  prompt?: SignInPrompt;
  readAt?: string;
  ready: boolean;
  site?: string;
  step?: SignInStep;
  usage: UsageWindow[];
  was?: string;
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

export interface ProgramSite {
  id: string;
  name: string;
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

export type PermissionState = "pending" | "allowed" | "refused" | "expired" | "ended";

export interface BoardMaterial {
  file?: KeptFile;
  name: string;
  revision: number;
  text: string;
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

export interface Steer {
  action: string;
  count: number;
  single: boolean;
}

export interface Talk {
  row: string;
  verb: string;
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

export interface BoardFile {
  bytes: number;
  name: string;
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

export type Outage = "passing" | "lasting";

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

export interface Heard {
  also: string[];
  lines: HeardLine[];
  through: number;
}

export type RunCause = "death" | "lost" | "runtime";

export interface Fill {
  categories?: ContextCategory[];
  model: string;
  tokens?: number;
  window: number;
}

export interface Unfit {
  act?: ActClass;
  cast: Cast;
  obstacle: Obstacle;
  why: string;
}

export type LimitStep = "account" | "agent" | "wait" | "stop";

export type Opening = "cold" | "warm" | "refused";

export type Seeding = "native" | "plain";

export interface Pressure {
  fill: number;
  live?: number;
  next: number;
  threshold: number;
}

export interface Quota {
  blocks: boolean;
  overage?: string;
  period?: QuotaPeriod;
  resets?: string;
  status: string;
  utilization?: number;
  window?: string;
}

export interface BranchPoint {
  alone?: boolean;
  entry: number;
  instead?: number;
  session: string;
}

export interface Parent {
  act: ActId;
  session: string;
}

export interface Source {
  from: string;
  kind: string;
  original?: string;
  ref: string;
}

export interface ReportedCost {
  amount: string;
  currency: string;
}

export interface LayerNow {
  attached: boolean;
  stands: LayerStand[];
  turns: number;
  untaken: string[];
}

export interface AccountHold {
  known: boolean;
  until: string;
}

export interface TurnLimit {
  at: string;
  resets?: string;
}

export interface SignInPrompt {
  code?: string;
  given: boolean;
  link: string;
  pastes: boolean;
  problem?: string;
  returns: boolean;
  until?: string;
}

export type SignInStep = "starting" | "waiting" | "reading";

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

export type ActClass = "read" | "write" | "run" | "fetch" | "door" | "helper" | "other";

export type ActEnd = "done" | "failed" | "refused";

export interface HeardLine {
  entry: number;
  session: string;
  text: string;
  to?: string[];
  who?: string;
}

export type Obstacle = "provider" | "driver" | "modelName" | "model" | "readOnly" | "ask" | "refuse";

export interface QuotaPeriod {
  allowance?: string;
  minutes: number;
  model?: string;
}

export interface LayerStand {
  does: Stance;
  had: number;
  inHand: number;
  kinds: string[];
  lastAt?: string;
  waiting: number;
}

export type Stance = "follows" | "takes" | "intercepts";
