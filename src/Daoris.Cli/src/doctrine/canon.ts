import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { compareOrdinal, digestBytes, listFiles, listMarkdown, readText, sha256 } from '../platform/fsx.ts';
import { DaorisError } from '../platform/errors.ts';
import type { Canon, CanonFile, Pack } from './records.ts';

/** What a document IS: always-loaded (a region), read-on-demand, or invoked by name. Where each lands is the layout's business. */
const TIERS = ['rules', 'knowledge', 'skills'];

/**
 * The canon ships INSIDE the package, so the pinned ref in a repo's manifest is itself the version pin and no command ever
 * fetches anything. In THIS repository the canon lives at the root instead, because it is data the whole project shares.
 * The published case is checked first, so an installed package can never resolve someone else's tree. `DAORIS_CANON`
 * overrides both; it is how the tests drive a fixture canon.
 */
export function resolveCanonRoot(packageRoot: string): string {
  if (process.env.DAORIS_CANON) return process.env.DAORIS_CANON;
  if (packageRoot.replace(/\\/g, '/').includes('/node_modules/')) return join(packageRoot, 'canon');
  return join(packageRoot, '..', '..', 'canon');
}

/**
 * Every tier of one pack, as source -> target pairs. Core is laid out exactly like a pack. Skills are listed whole, since a
 * skill's folder carries its templates and scripts with it.
 */
function tierFiles(canonRoot: string, pack: string, prefix: string): CanonFile[] {
  const files: CanonFile[] = [];
  for (const tier of TIERS) {
    const list = tier === 'skills' ? listFiles : listMarkdown;
    for (const file of list(join(canonRoot, prefix, tier))) {
      files.push({ pack, source: `${prefix}/${tier}/${file}`, target: `${tier}/${file}` });
    }
  }
  return files;
}

export function readCanon(canonRoot: string): Canon {
  if (!existsSync(canonRoot)) throw new DaorisError(`no canon at '${canonRoot}'`);
  const version = JSON.parse(readText(join(canonRoot, 'canon.json'))).version;
  const packs = new Map<string, Pack>();
  packs.set('core', {
    name: 'core',
    description: 'Universal workflow rules and discovery skills every repo gets.',
    files: tierFiles(canonRoot, 'core', 'core'),
  });

  const packsDir = join(canonRoot, 'packs');
  if (existsSync(packsDir)) {
    for (const entry of readdirSync(packsDir, { withFileTypes: true })) {
      if (!entry.isDirectory()) continue;
      const manifest = JSON.parse(readText(join(packsDir, entry.name, 'pack.json')));
      packs.set(entry.name, {
        name: entry.name,
        description: manifest.description,
        files: tierFiles(canonRoot, entry.name, `packs/${entry.name}`),
      });
    }
  }
  return { version, root: canonRoot, packs };
}

/**
 * A digest of the whole canon's content, which tells two canons of one version apart: versions order canons, a digest only
 * says whether they are the same.
 */
export function canonDigest(canon: Canon): string {
  const sources = [...canon.packs.values()].flatMap((pack) => pack.files.map((file) => file.source)).sort();
  return sha256(sources.map((source) => `${source} ${digestBytes(readFileSync(join(canon.root, source)))}\n`).join(''));
}

/** The files the manifest's packs select, core always, sorted by target. Two packs shipping one target is refused. */
export function resolveSelection(canon: Canon, packNames: readonly string[]): CanonFile[] {
  const packs: Pack[] = [];
  for (const name of ['core', ...packNames.filter((each) => each !== 'core')]) {
    const pack = canon.packs.get(name);
    if (!pack) {
      const available = [...canon.packs.keys()].filter((key) => key !== 'core').sort().join(', ');
      throw new DaorisError(`unknown pack '${name}' — available: ${available || '(none)'}`);
    }
    packs.push(pack);
  }

  const shippedBy = new Map<string, string>();
  for (const pack of packs) {
    for (const file of pack.files) {
      const other = shippedBy.get(file.target);
      if (other !== undefined && other !== pack.name) {
        throw new DaorisError(`packs '${other}' and '${pack.name}' both ship ${file.target} — one target has one source`);
      }
      shippedBy.set(file.target, pack.name);
    }
  }
  return packs.flatMap((pack) => pack.files).sort((a, b) => compareOrdinal(a.target, b.target));
}
