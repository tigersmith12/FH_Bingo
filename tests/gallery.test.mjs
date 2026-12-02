import assert from 'node:assert/strict';
import test from 'node:test';

import { gamePaths } from '../src/local/gamePaths.ts';
import { buildGalleryItems } from '../src/local/gallery.ts';
import { parseLocalization } from '../src/local/localization.ts';

const PATHS = gamePaths();
const CATALOG = {
  catalogVersion: 1,
  fish: [
    { id: 1, gameId: 5, latinName: 'Ballerus sapa' },
    { id: 286, gameId: 569, latinName: 'Unknown' },
    { id: 354, gameId: 420, latinName: null },
    { id: 400, gameId: null, latinName: 'Nullus fish' },
  ],
  maps: [
    { id: 4, gameId: 6, fishIds: [] },
    { id: 22, gameId: null, fishIds: [] },
  ],
};

const TABLES = parseLocalization({
  'fishLang.txt': [
    '[FISHES]',
    '5_Name=White-Eye Bream',
    '5_Latn=Ballerus sapa',
    '569_Name=Blackspot Seabream',
    '569_Latn=Pagellus bogaraveo',
    '420_Name=Krokodus',
  ].join('\r\n'),
  'maps.txt': '[MAP_NAMES]\n6_Name=Belarus: Dukora Pond\n',
  '_LANGINFO.xml': '<langinfo><lang full="English" short="EN"/></langinfo>',
}).tables;

test('gallery items without a language: Latin names / ids, texture paths by gameId', () => {
  const items = buildGalleryItems(CATALOG, null, PATHS);
  assert.deepEqual(items.fish, [
    { kind: 'fish', id: 1, gameId: 5, name: 'Ballerus sapa', latin: 'Ballerus sapa', texturePath: 'theFisher_Data/StreamingAssets/Textures/Fish/5.png' },
    { kind: 'fish', id: 286, gameId: 569, name: 'Fish #286', latin: null, texturePath: 'theFisher_Data/StreamingAssets/Textures/Fish/569.png' },
    { kind: 'fish', id: 354, gameId: 420, name: 'Fish #354', latin: null, texturePath: 'theFisher_Data/StreamingAssets/Textures/Fish/420.png' },
    { kind: 'fish', id: 400, gameId: null, name: 'Nullus fish', latin: 'Nullus fish', texturePath: null },
  ]);
  assert.deepEqual(items.maps, [
    { kind: 'map', id: 4, gameId: 6, name: 'Map #4', latin: null, texturePath: 'theFisher_Data/StreamingAssets/Textures/Bases/6.png' },
    { kind: 'map', id: 22, gameId: null, name: 'Map #22', latin: null, texturePath: null },
  ]);
});

test('gallery items with a loaded language: game names, file Latin fills "Unknown"/null, maps named', () => {
  const items = buildGalleryItems(CATALOG, TABLES, PATHS);
  assert.deepEqual(
    items.fish.map((f) => [f.id, f.name, f.latin]),
    [
      [1, 'White-Eye Bream', 'Ballerus sapa'],
      [286, 'Blackspot Seabream', 'Pagellus bogaraveo'],
      [354, 'Krokodus', null], // no Latin name anywhere
      [400, 'Nullus fish', 'Nullus fish'],
    ],
  );
  assert.deepEqual(
    items.maps.map((m) => [m.id, m.name, m.texturePath]),
    [
      [4, 'Belarus: Dukora Pond', 'theFisher_Data/StreamingAssets/Textures/Bases/6.png'],
      [22, 'Map #22', null],
    ],
  );
  // Every item is uniquely keyed by kind+id.
  const keys = [...items.fish, ...items.maps].map((i) => `${i.kind}-${i.id}`);
  assert.equal(new Set(keys).size, keys.length);
});
