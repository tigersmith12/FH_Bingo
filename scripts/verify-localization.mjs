#!/usr/bin/env node
/**
 * verify-localization.mjs — the proof gate for the game's localization files.
 *
 * Runs the app's real parser (src/local/localization.ts) over a folder of
 * language sub-folders and checks it against the committed catalog:
 *
 *   samples/English/{fishLang.txt,maps.txt,_LANGINFO.xml}
 *   samples/German/…
 *   samples/Russian/…
 *
 * The same layout the game uses under theFisher_Data/StreamingAssets/Localization,
 * so you can also point it straight at that folder on your PC:
 *
 *   node --experimental-strip-types scripts/verify-localization.mjs "E:\\…\\StreamingAssets\\Localization"
 *
 * PASS = every discovered language names all catalog fish and all game-mapped maps.
 * Also reports agreement with the committed public/data/i18n/<lang>.json tables
 * (by `_LANGINFO.xml` short code), which can be stale — the game files win.
 * Nothing is written; the files are never copied into the repo.
 */
import fs from 'node:fs/promises';
import path from 'node:path';
import process from 'node:process';

import { parseCatalog } from '../src/domain/catalog.ts';
import { gamePaths } from '../src/local/gamePaths.ts';
import { LocalFsError, discoverLanguages, loadLanguageFiles } from '../src/local/localFs.ts';
import { nameCoverage, parseLocalization, resolveFishName, resolveMapName } from '../src/local/localization.ts';

const PATHS = gamePaths();
const ORACLE_BY_SHORT = { EN: 'en', DE: 'de', RU: 'ru' };

/** Read-only LocalFs whose `Localization` folder is the given directory (language sub-folders inside). */
function localizationFolderFs(dir) {
  const toAbsolute = (gameRelative) => {
    if (gameRelative === PATHS.localization) return dir;
    if (gameRelative.startsWith(`${PATHS.localization}/`)) return path.join(dir, ...gameRelative.slice(PATHS.localization.length + 1).split('/'));
    return null; // nothing else is mounted
  };
  const notFound = (what, p) => new LocalFsError('NOT_A_DIRECTORY', `${what}: ${p}`);
  return {
    async listDirs(p) {
      const abs = toAbsolute(p);
      if (abs === null) throw notFound('not mounted', p);
      const entries = await fs.readdir(abs, { withFileTypes: true });
      return entries.filter((e) => e.isDirectory()).map((e) => e.name).sort();
    },
    async listFiles(p) {
      const abs = toAbsolute(p);
      if (abs === null) throw notFound('not mounted', p);
      const entries = await fs.readdir(abs, { withFileTypes: true });
      return entries.filter((e) => e.isFile()).map((e) => e.name).sort();
    },
    async isFile(p) {
      const abs = toAbsolute(p);
      if (abs === null) return false;
      try {
        return (await fs.stat(abs)).isFile();
      } catch {
        return false;
      }
    },
    async readText(p) {
      const abs = toAbsolute(p);
      if (abs === null) throw new LocalFsError('NOT_FOUND', p);
      return fs.readFile(abs, 'utf8');
    },
    async readFileUrl() {
      throw new LocalFsError('UNSUPPORTED', 'not needed for verification');
    },
  };
}

async function main() {
  const dir = path.resolve(process.argv[2] ?? 'samples');
  const localFs = localizationFolderFs(dir);
  const catalogPath = new URL('../public/data/catalog.json', import.meta.url);
  const catalog = parseCatalog(JSON.parse(await fs.readFile(catalogPath, 'utf8')));

  const languages = await discoverLanguages(localFs, PATHS);
  console.log(`verify-localization: ${dir}`);
  console.log(`catalog: ${catalog.fish.length} fish, ${catalog.maps.length} maps (${catalog.maps.filter((m) => m.gameId !== null).length} game-mapped)`);
  console.log(`languages discovered: ${languages.length} [${languages.join(', ')}]`);

  let pass = languages.length > 0;
  for (const language of languages) {
    const files = await loadLanguageFiles(localFs, PATHS, language);
    const { tables, language: info } = parseLocalization(files);
    const coverage = nameCoverage(tables, catalog);
    const label = info ? `${info.full} (${info.short ?? '?'})` : language;

    // Agreement with the committed derived tables (may be stale — informational).
    let oracle = 'no table';
    const oracleLang = info?.short ? ORACLE_BY_SHORT[info.short.toUpperCase()] : undefined;
    if (oracleLang) {
      try {
        const table = JSON.parse(await fs.readFile(new URL(`../public/data/i18n/${oracleLang}.json`, import.meta.url), 'utf8'));
        const stale = [];
        for (const fish of catalog.fish) {
          if (fish.gameId !== null && tables.fishNames.has(fish.gameId) && resolveFishName(tables, fish) !== table.fish[String(fish.id)]) {
            stale.push(`    gameId ${fish.gameId}: file "${resolveFishName(tables, fish)}" ≠ table "${table.fish[String(fish.id)]}"`);
          }
        }
        for (const map of catalog.maps) {
          if (map.gameId !== null && tables.mapNames.has(map.gameId) && resolveMapName(tables, map) !== table.maps[String(map.id)]) {
            stale.push(`    map gameId ${map.gameId}: file "${resolveMapName(tables, map)}" ≠ table "${table.maps[String(map.id)]}"`);
          }
        }
        oracle = `${oracleLang}.json: ${stale.length === 0 ? 'agrees' : `${stale.length} table entr${stale.length === 1 ? 'y is' : 'ies are'} stale (file wins)`}`;
        var staleLines = stale;
      } catch {
        oracle = `${oracleLang}.json: unreadable`;
      }
    }

    const mappedMaps = catalog.maps.filter((m) => m.gameId !== null).length;
    const ok = coverage.fish.named === coverage.fish.total && coverage.maps.named === mappedMaps;
    pass &&= ok;
    console.log(
      `  ${ok ? 'PASS' : 'FAIL'}  ${label.padEnd(16)} names: ${coverage.fish.named}/${coverage.fish.total} fish, ${coverage.maps.named}/${mappedMaps} game-mapped maps` +
        `  latin: ${tables.fishLatin.size}  ignored entries: ${tables.ignoredEntries}  ${info ? '' : '(no _LANGINFO.xml) '}oracle ${oracle}`,
    );
    for (const line of staleLines ?? []) console.log(line);
    if (!ok) {
      const missingFish = catalog.fish.filter((f) => f.gameId === null || !tables.fishNames.has(f.gameId)).map((f) => `${f.id}(game ${f.gameId ?? '-'})`);
      const missingMaps = catalog.maps.filter((m) => m.gameId !== null && !tables.mapNames.has(m.gameId)).map((m) => `${m.id}(game ${m.gameId})`);
      if (missingFish.length) console.log(`    fish without a name: ${missingFish.join(', ')}`);
      if (missingMaps.length) console.log(`    maps without a name: ${missingMaps.join(', ')}`);
    }
  }

  console.log(pass ? '\nRESULT  : PASS — every language names the whole catalog' : '\nRESULT  : FAIL — see above');
  process.exit(pass ? 0 : 1);
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : String(error));
  process.exit(2);
});
