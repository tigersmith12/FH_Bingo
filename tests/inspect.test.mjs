import assert from 'node:assert/strict';
import test from 'node:test';

import {
  LANG_INFO_FILE,
  LOCALIZATION_SUBPATH,
  fishTexturePath,
  gamePaths,
  mapTexturePath,
} from '../src/local/gamePaths.ts';
import { MemoryLocalFs } from '../src/local/localFs.ts';
import { inspectGameFolder, loadNamesFor } from '../src/local/inspect.ts';

const PATHS = gamePaths();
const CATALOG = {
  catalogVersion: 1,
  fish: [
    { id: 1, gameId: 5, latinName: 'Ballerus sapa' },
    { id: 286, gameId: 569, latinName: null },
  ],
  maps: [
    { id: 4, gameId: 6, fishIds: [] },
    { id: 22, gameId: null, fishIds: [] },
  ],
};

/** English/German/Russian (+ a Fonts folder that is not a language). */
function install({ brokenRussian = false, noGerman = false } = {}) {
  const files = {};
  const languages = ['English', 'Russian', 'Fonts'];
  if (!noGerman) languages.push('German');
  for (const language of languages) {
    if (language === 'Fonts') continue;
    files[`${LOCALIZATION_SUBPATH}/${language}/fishLang.txt`] =
      brokenRussian && language === 'Russian'
        ? '[MISC]\n5_Name=no fishes section\n' // genuinely malformed: no [FISHES]
        : ['[FISHES]', `5_Name=${language} bream`, '569_Name=Seabream'].join('\r\n');
    files[`${LOCALIZATION_SUBPATH}/${language}/maps.txt`] = '[MAP_NAMES]\n6_Name=Pond\n';
    if (language === 'English') {
      files[`${LOCALIZATION_SUBPATH}/${language}/${LANG_INFO_FILE}`] = '<langinfo><lang full="English" short="EN"/></langinfo>';
    } else if (language === 'German') {
      files[`${LOCALIZATION_SUBPATH}/${language}/${LANG_INFO_FILE}`] = '<langinfo><lang full="Deutsch" short="DE"/></langinfo>';
    } // Russian has no _LANGINFO.xml → label falls back to the folder name
  }
  files[fishTexturePath(PATHS, 5)] = new Blob(['png']);
  files[`${PATHS.mapTextures}/not-a-map.txt`] = 'x';
  return files;
}

test('inspectGameFolder: languages with labels, preferred language honored, textures counted', async () => {
  const fs = new MemoryLocalFs(install());
  const folder = await inspectGameFolder(fs, CATALOG, 'German');
  assert.equal(folder.fs, fs);
  assert.deepEqual(
    folder.languages.map((o) => [o.folder, o.label]),
    [
      ['English', 'English (EN)'],
      ['German', 'Deutsch (DE)'],
      ['Russian', 'Russian'],
    ],
  );
  assert.equal(folder.language, 'German');
  assert.deepEqual(folder.textures, { fish: { found: 1, total: 2 }, maps: { found: 0, total: 1 } });

  assert.equal((await inspectGameFolder(fs, CATALOG, null)).language, 'English');
  assert.equal((await inspectGameFolder(fs, CATALOG, 'Klingon')).language, 'English', 'unknown preference → first language');
  assert.equal((await inspectGameFolder(fs, null, null)).textures, null);

  const two = await inspectGameFolder(new MemoryLocalFs(install({ noGerman: true })), CATALOG, 'German');
  assert.equal(two.language, 'English', 'stale preference for a language no longer present is ignored');
  assert.deepEqual(two.languages.map((o) => o.folder), ['English', 'Russian']);
});

test('inspectGameFolder rejects wrong folders before returning anything', async () => {
  await assert.rejects(inspectGameFolder(new MemoryLocalFs({ 'Documents/a.txt': 'x' }), CATALOG, null), {
    code: 'NOT_A_GAME_INSTALL',
  });
  // Complete layout but no language folders with the text files.
  const files = { [`${PATHS.localization}/readme.txt`]: 'x', [fishTexturePath(PATHS, 5)]: new Blob(), [mapTexturePath(PATHS, 6)]: new Blob() };
  await assert.rejects(inspectGameFolder(new MemoryLocalFs(files), CATALOG, null), (error) => {
    assert.equal(error.code, 'NOT_A_GAME_INSTALL');
    assert.match(error.message, /No language folders/);
    return true;
  });
});

test('loadNamesFor: ready with coverage, or an error state — never a throw, never another language', async () => {
  const fs = new MemoryLocalFs(install({ brokenRussian: true }));

  const english = await loadNamesFor(fs, 'English', CATALOG);
  assert.equal(english.status, 'ready');
  assert.deepEqual([...english.tables.fishNames], [[5, 'English bream'], [569, 'Seabream']]);
  assert.deepEqual(english.coverage, { fish: { named: 2, total: 2 }, maps: { named: 1, total: 2 } });

  const russian = await loadNamesFor(fs, 'Russian', CATALOG);
  assert.equal(russian.status, 'error');
  assert.match(russian.message, /no \[FISHES\] section/);
  assert.equal(russian.tables, undefined);

  const missing = await loadNamesFor(fs, 'Fonts', CATALOG);
  assert.equal(missing.status, 'error');
  assert.match(missing.message, /missing fishLang\.txt/);

  const noCatalog = await loadNamesFor(fs, 'English', null);
  assert.equal(noCatalog.status, 'ready');
  assert.equal(noCatalog.coverage, null);
});
