import assert from 'node:assert/strict';
import test from 'node:test';

import {
  LocalizationError,
  MAX_LOCALIZATION_CHARS,
  nameCoverage,
  parseFishLang,
  parseIni,
  parseLangInfo,
  parseLocalization,
  parseMapNames,
  resolveFishName,
  resolveMapName,
} from '../src/local/localization.ts';

/** Synthetic fixture reproducing every quirk observed in the owner's three files. */
const FISHLANG = [
  '\uFEFF[MISC]',
  '',
  '[MESSAGES]',
  '',
  '[TYPES]',
  'type_1=Non-predatory',
  '',
  '[SMALLFISHES]',
  '//--52_NameSmall=Young Bream',
  '',
  '[FISHES]',
  '0_Name=Any fish', // id 0 is not a species
  '636_Name=Sharpnose example',
  '636_Latn=Exampleus fishus',
  '19_Latn = Padded latin', // spaces around '='
  '78_Latn=', // empty value
  '-1_Name=Mutante', // negative id
  '-2_Name=Ice fish',
  '73_Sex=0', // other suffix
  '103_sex=0', // other suffix, lowercase
  '52_NameSmall=Small bream', // other suffix
  '------------------------', // separator without '='
  '636_Name=Sharpnose example', // identical duplicate
  '70_Latn=', // empty …
  '70_Latn=Abramis exampleus', // … then filled → wins
  '548_Latn=Verbose (Shad)', // differing duplicates …
  '548_Latn=Concise latin', // … last one wins
  '101_Name=  Padded name  ', // trailing/leading spaces
  ';comment=1',
  '#other=2',
].join('\r\n');

const MAPS = [
  '[MAP_NAMES]',
  '',
  '1_Name=Germany: Example',
  '13_Name=USA: "Thousand Islands"', // quotes are part of the value
  '185_Name=Rescue of «Thing»',
  '0_Name=Any',
  '1_Name=Germany: Example',
  "101_Name=Karpinsky's Farm",
].join('\r\n');

test('parseIni: sections are upper-cased, comments/blank/separator lines skipped, BOM stripped', () => {
  const sections = parseIni(FISHLANG);
  assert.deepEqual([...sections.keys()], ['MISC', 'MESSAGES', 'TYPES', 'SMALLFISHES', 'FISHES']);
  assert.deepEqual(sections.get('TYPES'), [{ key: 'type_1', value: 'Non-predatory' }]);
  assert.deepEqual(sections.get('SMALLFISHES'), [], 'commented line is not an entry');
  const fishes = sections.get('FISHES');
  assert.equal(fishes.some((e) => e.key === '------------------------'), false);
  assert.ok(fishes.every((e) => e.value === e.value.trim() && e.value.length > 0));
  assert.deepEqual(parseIni('a=1\r\nB = 2 \n[c]\r\n; x=1\r\n').get(''), [
    { key: 'a', value: '1' },
    { key: 'B', value: '2' },
  ]);
  assert.deepEqual(parseIni(''), new Map());
});

test('parseFishLang: last non-empty value wins, quirks ignored, everything else counted', () => {
  const tables = parseFishLang(FISHLANG);
  assert.deepEqual([...tables.fishNames], [
    [636, 'Sharpnose example'],
    [101, 'Padded name'],
  ]);
  assert.deepEqual([...tables.fishLatin], [
    [636, 'Exampleus fishus'],
    [19, 'Padded latin'],
    [70, 'Abramis exampleus'],
    [548, 'Concise latin'],
  ]);
  assert.equal(tables.ignoredEntries, 6, '0_Name, -1_Name, -2_Name, 73_Sex, 103_sex, 52_NameSmall');
});

test('parseFishLang: differing duplicate names resolve to the last one', () => {
  const tables = parseFishLang('[FISHES]\n606_Name=First\n606_Name=Second\n');
  assert.equal(tables.fishNames.get(606), 'Second');
});

test('parseMapNames: <id>_Name under [MAP_NAMES], values verbatim', () => {
  const tables = parseMapNames(MAPS);
  assert.deepEqual([...tables.mapNames], [
    [1, 'Germany: Example'],
    [13, 'USA: "Thousand Islands"'],
    [185, 'Rescue of «Thing»'],
    [101, "Karpinsky's Farm"],
  ]);
  assert.equal(tables.ignoredEntries, 1, '0_Name');
});

test('missing sections, empty sections and oversized files fail loudly', () => {
  assert.throws(() => parseFishLang('[TYPES]\ntype_1=x\n'), { code: 'MISSING_SECTION', name: 'LocalizationError' });
  assert.throws(() => parseFishLang('[FISHES]\n73_Sex=0\n'), { code: 'NO_ENTRIES' });
  assert.throws(() => parseMapNames('[FISHES]\n1_Name=x\n'), { code: 'MISSING_SECTION' });
  assert.throws(() => parseMapNames('[MAP_NAMES]\n'), { code: 'NO_ENTRIES' });
  assert.throws(() => parseIni('x'.repeat(MAX_LOCALIZATION_CHARS + 1)), { code: 'FILE_TOO_LARGE' });
  assert.throws(() => parseFishLang('a'.repeat(MAX_LOCALIZATION_CHARS + 1)), (error) => error instanceof LocalizationError);
});

test('parseLangInfo: reads <lang> attributes (indentation/quote style agnostic), null when unusable', () => {
  assert.deepEqual(
    parseLangInfo('<?xml version="1.0" encoding="UTF-8"?>\r\n<langinfo>\r\n\t<lang full="English" stname="english" short="EN" chatchannel="english" codepage="65001"/>\r\n</langinfo>\r\n'),
    { full: 'English', short: 'EN', stname: 'english', chatchannel: 'english', codepage: '65001' },
  );
  assert.deepEqual(
    parseLangInfo('<?xml version="1.0" encoding="UTF-8"?>\n<langinfo>\n  <lang full="Deutsch"   stname="Deutsch" short="DE" chatchannel="german" codepage="65001"/>\n</langinfo>\n'),
    { full: 'Deutsch', short: 'DE', stname: 'Deutsch', chatchannel: 'german', codepage: '65001' },
  );
  assert.equal(parseLangInfo(`<?xml version='1.0'?><langinfo><lang full='Русский' short='RU' codepage='utf8'/></langinfo>`).short, 'RU');
  assert.equal(parseLangInfo(null), null);
  assert.equal(parseLangInfo(''), null);
  assert.equal(parseLangInfo('<langinfo><lang short="XX"/></langinfo>'), null, 'no full name');
  assert.equal(parseLangInfo('<html>not this</html>'), null);
  assert.equal(parseLangInfo('<a'.repeat(10)), null);
});

test('parseLocalization combines the three files; _LANGINFO.xml optional', () => {
  const result = parseLocalization({ 'fishLang.txt': FISHLANG, 'maps.txt': MAPS, '_LANGINFO.xml': null });
  assert.equal(result.language, null);
  assert.equal(result.tables.fishNames.size, 2);
  assert.equal(result.tables.fishLatin.size, 4);
  assert.equal(result.tables.mapNames.size, 4);
  assert.equal(result.tables.ignoredEntries, 7, 'six fish quirks + map id 0');
  assert.equal(result.tables.fishNames, result.tables.fishNames, 'maps are stable references');

  const withInfo = parseLocalization({
    'fishLang.txt': FISHLANG,
    'maps.txt': MAPS,
    '_LANGINFO.xml': '<langinfo><lang full="English" short="EN"/></langinfo>',
  });
  assert.equal(withInfo.language?.full, 'English');
  assert.throws(
    () => parseLocalization({ 'fishLang.txt': '[MISC]\n', 'maps.txt': MAPS, '_LANGINFO.xml': null }),
    { code: 'MISSING_SECTION' },
  );
});

test('resolveFishName: game name → catalog Latin name → file Latin name → id; never another language', () => {
  const { tables } = parseLocalization({ 'fishLang.txt': FISHLANG, 'maps.txt': MAPS, '_LANGINFO.xml': null });
  assert.equal(resolveFishName(tables, { id: 1, gameId: 636, latinName: 'Old latin' }), 'Sharpnose example');
  assert.equal(resolveFishName(tables, { id: 2, gameId: 999, latinName: 'Catalogus latinus' }), 'Catalogus latinus');
  assert.equal(resolveFishName(tables, { id: 3, gameId: null, latinName: 'Nullus fish' }), 'Nullus fish');
  assert.equal(resolveFishName(tables, { id: 4, gameId: 548, latinName: 'Unknown' }), 'Concise latin');
  assert.equal(resolveFishName(tables, { id: 5, gameId: 424242, latinName: null }), 'Fish #5');
  assert.equal(resolveFishName(tables, { id: 6, gameId: null, latinName: null }), 'Fish #6');
});

test('resolveMapName and nameCoverage against a mini catalog', () => {
  const { tables } = parseLocalization({ 'fishLang.txt': FISHLANG, 'maps.txt': MAPS, '_LANGINFO.xml': null });
  assert.equal(resolveMapName(tables, { id: 4, gameId: 1, fishIds: [] }), 'Germany: Example');
  assert.equal(resolveMapName(tables, { id: 22, gameId: null, fishIds: [] }), 'Map #22');
  assert.equal(resolveMapName(tables, { id: 9, gameId: 777, fishIds: [] }), 'Map #9');

  const catalog = {
    catalogVersion: 1,
    fish: [
      { id: 1, gameId: 636, latinName: null },
      { id: 2, gameId: 101, latinName: null },
      { id: 3, gameId: 999, latinName: null },
      { id: 4, gameId: null, latinName: null },
    ],
    maps: [
      { id: 4, gameId: 1, fishIds: [] },
      { id: 22, gameId: null, fishIds: [] },
    ],
  };
  assert.deepEqual(nameCoverage(tables, catalog), {
    fish: { named: 2, total: 4 },
    maps: { named: 1, total: 2 },
  });
});
