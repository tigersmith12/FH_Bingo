/**
 * Embedded fallback map name localization.
 *
 * Ships with the app so map names are available in the dropdown even when no
 * game folder is picked and no `public/local-assets/` are present. Sourced
 * from the game's own `maps.txt` files (English, German, Russian).
 *
 * English is the primary language; German and Russian fill gaps English
 * doesn't cover.
 */

/** English map names: map gameId → display name. */
const enMapNames: Map<number, string> = new Map([
  [1, 'Germany: Wasserdamm'],
  [2, 'Russia: r. Pra'],
  [3, 'France: Perruchet Ponds'],
  [4, 'Finland: Kulgu Lake'],
  [5, 'Ukraine: Dnepr Delta'],
  [6, 'Belarus: Dukora Pond'],
  [7, 'Italy: r. Po'],
  [8, 'Poland: r. San'],
  [9, 'Serbia: r. Danube'],
  [10, 'Azerbaijan: Caspian Sea'],
  [11, 'Norway'],
  [12, 'Czech: Rybaviсy Pond'],
  [13, 'USA: "Thousand Islands"'],
  [14, 'Netherlands: Channel'],
  [15, 'Atom: Wasteland'],
  [16, 'Siberia: Yenisei'],
  [17, 'GB Scotland: Loch Maro'],
  [18, 'Kazakhstan: Zhasymbay'],
  [19, 'Russia: r. Pechora'],
  [20, 'Madeira Archipelago'],
  [21, 'Russia: r. Don'],
  [22, 'Switzerland: Alps'],
  [23, 'China: Henan Lake'],
  [24, 'Greenland: Tiniteqilaaq'],
  [25, 'Bulgaria: Luda Kamchia'],
  [26, 'Russia: Volga River'],
  [27, 'Bavaria: Lech River'],
  [28, 'Russia: r. Kola'],
  [29, 'Spain: Ebro Reservoir'],
  [30, 'Thailand: Cheo Lan Lake'],
  [31, 'Cameroon: Chad Lake'],
  [32, 'Belarus: Yelsky Fish Farm'],
  [100, "Angler's House: Neman"],
  [101, "Karpinsky's Farm"],
  [180, 'Winter Fairy Tale'],
  [185, 'Rescue of «Chelyuskin»'],
]);

/** German map names, used to fill gaps English doesn't cover. */
const deMapNames: Map<number, string> = new Map([
  [11, 'Norwegen: Neidager Fjord'],
  [13, 'USA / Kanada: Ontario "1000 Inseln"'],
  [14, 'Niederlande: Am Kanal'],
  [15, 'Atom: ÖDLAND'],
  [17, 'Schottland: Loch-Maro'],
  [18, 'Kasachstan: Zhusymbay-See'],
  [19, 'Russland: Oberes Petschora'],
  [20, 'Portugal: Madeira'],
  [22, 'Schweiz: Alpen'],
  [23, 'China: Henan-See'],
  [24, 'Grönland: Kangerlussuaq'],
  [26, 'Russland: Fluss Wolga'],
  [27, 'Bayern: Fluss Lech'],
  [28, 'Russland: Fluss Kola'],
  [29, 'Spanien: Ebro-Stausee'],
  [30, 'Thailand: See Cheo Lan'],
  [31, 'Kamerun: Tschadsee'],
  [32, 'Belarus: Fischzucht Jelskij'],
  [100, 'Fischerhaus'],
  [101, 'Anwesen der Karpinski'],
  [180, 'Wintermärchen'],
  [185, 'Rettung der «Cheliuskin»'],
]);

/** Russian map names, used to fill gaps English and German don't cover. */
const ruMapNames: Map<number, string> = new Map([
  [30, 'Беларусь рыбхоз Ельский'],
  [31, 'Вьетнам р. Меконг'],
  [102, 'Таверна "Гарцующий карп"'],
]);

/**
 * Merged map name table. English wins on conflict; German and Russian fill
 * gaps English doesn't cover.
 */
export const fallbackMapNames: Map<number, string> = new Map();

for (const [id, name] of ruMapNames) fallbackMapNames.set(id, name);
for (const [id, name] of deMapNames) fallbackMapNames.set(id, name);
for (const [id, name] of enMapNames) fallbackMapNames.set(id, name);

/** Resolve a map name from the embedded fallback tables. Returns null if unknown. */
export function resolveFallbackMapName(mapId: number): string | null {
  return fallbackMapNames.get(mapId) ?? null;
}
