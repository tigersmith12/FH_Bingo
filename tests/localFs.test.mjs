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
  textureCoverage,
  verifyGameLayout,
} from '../src/local/localFs.ts';
import { mountFromInput, mountsToLocalFs, pickerSupport, supportsDirectoryPicker } from '../src/local/picker.ts';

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

test('verifyGameLayout accepts a real install and explains every kind of wrong folder', async () => {
  await verifyGameLayout(new MemoryLocalFs(fakeInstall()), PATHS); // ok

  await assert.rejects(verifyGameLayout(new MemoryLocalFs({}), PATHS), (error) => {
    assert.ok(error instanceof LocalFsError);
    assert.equal(error.code, 'NOT_A_GAME_INSTALL');
    assert.match(error.message, /empty/i);
    return true;
  });
  await assert.rejects(
    verifyGameLayout(new MemoryLocalFs({ 'Documents/notes.txt': 'x', 'theFisher_Data/x': 'y' }), PATHS),
    (error) => {
      assert.equal(error.code, 'NOT_A_GAME_INSTALL');
      assert.match(error.message, /thefisher_data/i);
      return true;
    },
  );
  // Picked theFisher_Data itself by mistake → no theFisher_Data inside it.
  await assert.rejects(
    verifyGameLayout(new MemoryLocalFs({ 'StreamingAssets/Textures/Fish/5.png': new Blob() }), PATHS),
    { code: 'NOT_A_GAME_INSTALL' },
  );
  // Data folder present but incomplete (no Textures).
  const noTextures = fakeInstall();
  for (const key of Object.keys(noTextures)) if (key.includes('/Textures/')) delete noTextures[key];
  await assert.rejects(verifyGameLayout(new MemoryLocalFs(noTextures), PATHS), (error) => {
    assert.equal(error.code, 'NOT_A_GAME_INSTALL');
    assert.match(error.message, /Textures/);
    return true;
  });
});

test('textureCoverage counts only <gameId>.png files and ignores unmapped entries', async () => {
  const miniCatalog = {
    fish: [{ gameId: 5 }, { gameId: 569 }, { gameId: 7 }, { gameId: null }],
    maps: [{ gameId: 6 }, { gameId: null }, { gameId: 99 }],
  };
  assert.deepEqual(await textureCoverage(new MemoryLocalFs(fakeInstall()), PATHS, miniCatalog), {
    fish: { found: 2, total: 3 },
    maps: { found: 1, total: 2 },
  });
  // Variants (5_0.png) do not count as the base texture of another id.
  assert.deepEqual(await textureCoverage(new MemoryLocalFs({ [`${FISH_TEXTURES_SUBPATH}/5_0.png`]: new Blob() }), PATHS, {
    fish: [{ gameId: 5 }],
    maps: [],
  }), { fish: { found: 0, total: 1 }, maps: { found: 0, total: 0 } });

  // Full install against the committed catalog.
  const catalog = JSON.parse(fs.readFileSync(new URL('../public/data/catalog.json', import.meta.url), 'utf8'));
  const files = {};
  for (const fish of catalog.fish) if (fish.gameId !== null) files[fishTexturePath(PATHS, fish.gameId)] = new Blob();
  delete files[fishTexturePath(PATHS, catalog.fish.at(-1).gameId)]; // one missing texture
  for (const map of catalog.maps) if (map.gameId !== null) files[mapTexturePath(PATHS, map.gameId)] = new Blob();
  assert.deepEqual(await textureCoverage(new MemoryLocalFs(files), PATHS, catalog), {
    fish: { found: 283, total: 284 },
    maps: { found: 30, total: 30 },
  });
});

test('folder-input mounting: webkitRelativePath is stripped of the picked folder name', async () => {
  assert.equal(supportsDirectoryPicker(), false, 'no window in Node');
  const picked = (relativePath, content) => {
    const blob = new Blob([content]);
    Object.defineProperty(blob, 'webkitRelativePath', { value: relativePath });
    return blob;
  };
  const localization = mountFromInput(LOCALIZATION_SUBPATH, [
    picked('Localization/English/fishLang.txt', 'English fish'),
    picked('Localization/English/maps.txt', 'English maps'),
    picked('Localization/Russian/fishLang.txt', 'Русский'),
    picked('Localization/Russian/maps.txt', 'Карты'),
    picked('Localization/Fonts/arial.ttf', 'font'),
  ]);
  const fish = mountFromInput(FISH_TEXTURES_SUBPATH, [
    picked('Fish/5.png', 'a'),
    picked('Fish/569.png', 'b'),
    picked('Fish/5_0.png', 'c'),
  ]);
  const bases = mountFromInput(MAP_TEXTURES_SUBPATH, [picked('Bases/6.png', 'd')]);

  assert.deepEqual(localization.files.map((f) => f.relativePath), [
    'English/fishLang.txt',
    'English/maps.txt',
    'Russian/fishLang.txt',
    'Russian/maps.txt',
    'Fonts/arial.ttf',
  ]);

  // Missing mounts are skipped; three mounts give the full picture.
  const partial = mountsToLocalFs([localization, null, null]);
  await assert.rejects(verifyGameLayout(partial, PATHS), { code: 'NOT_A_GAME_INSTALL' });
  const full = mountsToLocalFs([localization, fish, bases]);
  await verifyGameLayout(full, PATHS);
  assert.deepEqual(await discoverLanguages(full, PATHS), ['English', 'Russian']);
  assert.equal((await loadLanguageFiles(full, PATHS, 'Russian'))['maps.txt'], 'Карты');
  assert.deepEqual(await textureCoverage(full, PATHS, { fish: [{ gameId: 569 }], maps: [{ gameId: 6 }] }), {
    fish: { found: 1, total: 1 },
    maps: { found: 1, total: 1 },
  });
  assert.deepEqual(mountFromInput(MAP_TEXTURES_SUBPATH, null).files, []);
  assert.deepEqual(FALLBACK_MOUNTS.map((m) => m.label), [
    'StreamingAssets/Localization',
    'StreamingAssets/Textures/Fish',
    'StreamingAssets/Textures/Bases',
  ]);
});

test('folder-input mounting: picking a parent folder (e.g. the whole game) still lands on the right subpath', async () => {
  const picked = (relativePath, content) => {
    const blob = new Blob([content]);
    Object.defineProperty(blob, 'webkitRelativePath', { value: relativePath });
    return blob;
  };
  // User picked "theFisher Online" (the game root) for the Localization row.
  const fromRoot = mountFromInput(LOCALIZATION_SUBPATH, [
    picked('theFisher Online/theFisher_Data/StreamingAssets/Localization/English/fishLang.txt', 'en'),
    picked('theFisher Online/theFisher_Data/StreamingAssets/Localization/German/maps.txt', 'de'),
  ]);
  assert.deepEqual(fromRoot.files.map((f) => f.relativePath), ['English/fishLang.txt', 'German/maps.txt']);
  // Case-insensitive detection (Windows paths), prefix length is identical.
  const oddCase = mountFromInput(LOCALIZATION_SUBPATH, [
    picked('data/TheFisher_Data/StreamingAssets/LOCALIZATION/English/fishLang.txt', 'en'),
  ]);
  assert.deepEqual(oddCase.files.map((f) => f.relativePath), ['English/fishLang.txt']);
  // A folder that merely contains the word is NOT treated as the subpath.
  const unrelated = mountFromInput(LOCALIZATION_SUBPATH, [
    picked('LocalizationBackup/English/fishLang.txt', 'en'),
  ]);
  assert.deepEqual(unrelated.files.map((f) => f.relativePath), ['English/fishLang.txt']);
  const local = mountsToLocalFs([fromRoot, null, null]);
  assert.equal(await local.isFile(`${LOCALIZATION_SUBPATH}/English/fishLang.txt`), true);
  assert.equal(await local.readText(`${LOCALIZATION_SUBPATH}/German/maps.txt`), 'de');
});

test('picker diagnostics degrade safely outside a browser', () => {
  assert.equal(supportsDirectoryPicker(), false);
  const support = pickerSupport();
  assert.equal(support.supported, false);
  assert.equal(support.browser, 'unknown browser');
  assert.match(support.detail, /three folder picks/);
});
