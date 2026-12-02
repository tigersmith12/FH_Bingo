import assert from 'node:assert/strict';
import fs from 'node:fs';
import test from 'node:test';

import {
  FISH_TEXTURES_SUBPATH,
  LANG_INFO_FILE,
  LOCALIZATION_SUBPATH,
  MAP_TEXTURES_SUBPATH,
  fishTexturePath,
  gamePaths,
  isGameInstallLayout,
  joinGamePath,
  languageDir,
  languageFiles,
  mapTexturePath,
  parseFishTextureName,
  baseName,
} from '../src/local/gamePaths.ts';
import {
  FALLBACK_MOUNTS,
  LocalFsError,
  MemoryLocalFs,
  discoverLanguages,
  fileListsToLocalFs,
  loadLanguageFiles,
} from '../src/local/localFs.ts';

const PATHS = gamePaths();

/** A fake install laid out like the owner's: three languages, a few textures. */
function fakeInstall() {
  const files = {};
  for (const language of ['English', 'Russian', 'German']) {
    files[`${LOCALIZATION_SUBPATH}/${language}/fishLang.txt`] = `${language} fish names`;
    files[`${LOCALIZATION_SUBPATH}/${language}/maps.txt`] = `${language} map names`;
    files[`${LOCALIZATION_SUBPATH}/${language}/${LANG_INFO_FILE}`] = `<info lang="${language}" />`;
  }
  // A folder without the text files must not be offered as a language.
  files[`${LOCALIZATION_SUBPATH}/Fonts/arial.ttf`] = 'font';
  for (const name of ['5.png', '5_0.png', '5_3.png', '569.png']) {
    files[`${FISH_TEXTURES_SUBPATH}/${name}`] = new Blob(['png']);
  }
  files[`${MAP_TEXTURES_SUBPATH}/6.png`] = new Blob(['png']);
  return files;
}

test('game-relative paths match the owner-defined install layout', () => {
  assert.equal(LOCALIZATION_SUBPATH, 'theFisher_Data/StreamingAssets/Localization');
  assert.equal(FISH_TEXTURES_SUBPATH, 'theFisher_Data/StreamingAssets/Textures/Fish');
  assert.equal(MAP_TEXTURES_SUBPATH, 'theFisher_Data/StreamingAssets/Textures/Bases');

  for (const language of ['English', 'Russian', 'German']) {
    assert.deepEqual(languageFiles(PATHS, language), {
      'fishLang.txt': `theFisher_Data/StreamingAssets/Localization/${language}/fishLang.txt`,
      'maps.txt': `theFisher_Data/StreamingAssets/Localization/${language}/maps.txt`,
      '_LANGINFO.xml': `theFisher_Data/StreamingAssets/Localization/${language}/_LANGINFO.xml`,
    });
  }

  assert.equal(fishTexturePath(PATHS, 569), 'theFisher_Data/StreamingAssets/Textures/Fish/569.png');
  assert.equal(fishTexturePath(PATHS, 5, 2), 'theFisher_Data/StreamingAssets/Textures/Fish/5_2.png');
  assert.equal(mapTexturePath(PATHS, 6), 'theFisher_Data/StreamingAssets/Textures/Bases/6.png');
});

test('joinGamePath and baseName normalise separators and empty parts', () => {
  assert.equal(joinGamePath('a', '', 'b//c/', '/d'), 'a/b/c/d');
  assert.equal(joinGamePath(), '');
  assert.equal(joinGamePath(''), '');
  assert.equal(baseName('a/b/c.txt'), 'c.txt');
  assert.equal(baseName(''), '');
  assert.equal(languageDir(PATHS, 'English'), 'theFisher_Data/StreamingAssets/Localization/English');
});

test('fish texture names parse like the sync script does', () => {
  assert.deepEqual(parseFishTextureName('569.png'), { gameId: 569, variant: undefined });
  assert.deepEqual(parseFishTextureName('5_0.png'), { gameId: 5, variant: 0 });
  assert.deepEqual(parseFishTextureName('5_3.PNG'), { gameId: 5, variant: 3 });
  for (const bad of ['Back.jpg', '569.pngx', 'x.png', '5_.png', '5_a.png', '1,5.png', '']) {
    assert.equal(parseFishTextureName(bad), null, `should reject ${bad}`);
  }
});

test('a folder is a game install when it contains theFisher_data (case-insensitive)', () => {
  assert.ok(isGameInstallLayout(['theFisher_Data', 'MonoBleedingEdge', 'UnityPlayer.dll']));
  assert.ok(isGameInstallLayout(['THEFISHER_DATA']));
  assert.equal(isGameInstallLayout(['Windows', 'Data']), false);
  assert.equal(isGameInstallLayout([]), false);
});

test('MemoryLocalFs lists folders/files and rejects unknown folders', async () => {
  const local = new MemoryLocalFs(fakeInstall());

  assert.deepEqual(await local.listDirs(''), ['theFisher_Data']);
  assert.deepEqual(await local.listDirs(PATHS.localization), ['English', 'Fonts', 'German', 'Russian']);
  assert.deepEqual(await local.listFiles(languageDir(PATHS, 'English')), [
    '_LANGINFO.xml',
    'fishLang.txt',
    'maps.txt',
  ]);
  // Default (code-unit) sort: '.', '5' < '_' — same order every adapter produces.
  assert.deepEqual(await local.listFiles(PATHS.fishTextures), ['5.png', '569.png', '5_0.png', '5_3.png']);
  assert.equal(await local.isFile(fishTexturePath(PATHS, 569)), true);
  assert.equal(await local.isFile(fishTexturePath(PATHS, 999)), false);
  assert.equal(await local.readText(languageFiles(PATHS, 'Russian')['fishLang.txt']), 'Russian fish names');

  await assert.rejects(local.listDirs('nope'), { code: 'NOT_A_DIRECTORY', name: 'LocalFsError' });
  await assert.rejects(local.readText('missing.txt'), { code: 'NOT_FOUND' });
  const url = await local.readFileUrl(mapTexturePath(PATHS, 6));
  assert.match(url, /^blob:/);
  URL.revokeObjectURL(url);
});

test('discoverLanguages offers exactly the folders holding fishLang.txt + maps.txt', async () => {
  const local = new MemoryLocalFs(fakeInstall());
  assert.deepEqual(await discoverLanguages(local, PATHS), ['English', 'German', 'Russian']);

  const empty = new MemoryLocalFs({});
  await assert.rejects(discoverLanguages(empty, PATHS), { code: 'NOT_A_DIRECTORY' });
});

test('loadLanguageFiles reads the chosen language only — no fallback, required files enforced', async () => {
  const local = new MemoryLocalFs(fakeInstall());

  const english = await loadLanguageFiles(local, PATHS, 'English');
  assert.equal(english['fishLang.txt'], 'English fish names');
  assert.equal(english['maps.txt'], 'English map names');
  assert.equal(english['_LANGINFO.xml'], '<info lang="English" />');

  // _LANGINFO.xml is optional.
  const files = fakeInstall();
  delete files[`${LOCALIZATION_SUBPATH}/German/${LANG_INFO_FILE}`];
  const german = await loadLanguageFiles(new MemoryLocalFs(files), PATHS, 'German');
  assert.equal(german['_LANGINFO.xml'], null);
  assert.equal(german['fishLang.txt'], 'German fish names');

  // A missing text file is an error, never a silent switch to another language.
  const broken = fakeInstall();
  delete broken[`${LOCALIZATION_SUBPATH}/Russian/maps.txt`];
  await assert.rejects(loadLanguageFiles(new MemoryLocalFs(broken), PATHS, 'Russian'), {
    code: 'NOT_FOUND',
    name: 'LocalFsError',
  });
  await assert.rejects(loadLanguageFiles(local, PATHS, 'Fonts'), { code: 'NOT_FOUND' });
});

test('folder-input fallback: mounting picked lists at their subpaths yields the same view', async () => {
  const mountFor = (subpath) => {
    const prefix = `${subpath}/`;
    return Object.entries(fakeInstall())
      .filter(([path]) => path.startsWith(prefix))
      .map(([path, body]) => ({ relativePath: path.slice(prefix.length), file: new Blob([String(body)]) }));
  };
  assert.deepEqual(
    FALLBACK_MOUNTS.map((m) => m.subpath),
    [LOCALIZATION_SUBPATH, FISH_TEXTURES_SUBPATH, MAP_TEXTURES_SUBPATH],
  );

  const local = fileListsToLocalFs(
    FALLBACK_MOUNTS.map((mount) => ({ subpath: mount.subpath, files: mountFor(mount.subpath) })),
  );
  assert.deepEqual(await discoverLanguages(local, PATHS), ['English', 'German', 'Russian']);
  const russian = await loadLanguageFiles(local, PATHS, 'Russian');
  assert.equal(russian['fishLang.txt'], 'Russian fish names');
  assert.equal(await local.isFile(fishTexturePath(PATHS, 5, 3)), true);
  assert.equal(await local.isFile(mapTexturePath(PATHS, 6)), true);
  assert.ok(local instanceof LocalFsError === false);
});

test('every catalog gameId maps to a texture path inside the layout the owner defined', () => {
  const catalog = JSON.parse(
    fs.readFileSync(new URL('../public/data/catalog.json', import.meta.url), 'utf8'),
  );
  for (const fish of catalog.fish) {
    if (fish.gameId === null) continue;
    const path = fishTexturePath(PATHS, fish.gameId);
    assert.equal(path, `theFisher_Data/StreamingAssets/Textures/Fish/${fish.gameId}.png`);
    assert.deepEqual(parseFishTextureName(baseName(path)), { gameId: fish.gameId, variant: undefined });
  }
  const mappedMaps = catalog.maps.filter((m) => m.gameId !== null);
  assert.equal(mappedMaps.length, 30, 'siteIds 22 and 24 have no game mapping');
  for (const map of mappedMaps) {
    assert.equal(mapTexturePath(PATHS, map.gameId), `theFisher_Data/StreamingAssets/Textures/Bases/${map.gameId}.png`);
  }
});
