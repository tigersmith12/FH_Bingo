#!/usr/bin/env node
import { cpSync, existsSync, mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const gameDir = process.argv[2];
if (!gameDir) {
  console.error('Usage: node scripts/sync-local-assets.mjs "<path-to-theFisher-Online>"');
  process.exit(1);
}

const root = resolve(gameDir);
const streaming = join(root, 'theFisher_Data', 'StreamingAssets');
if (!existsSync(streaming)) {
  console.error(`Could not find ${streaming}`);
  process.exit(1);
}

const destRoot = resolve('public', 'local-assets');
mkdirSync(destRoot, { recursive: true });

for (const sub of ['Localization', join('Textures', 'Fish'), join('Textures', 'Bases')]) {
  const src = join(streaming, sub);
  const dst = join(destRoot, sub);
  if (existsSync(src)) {
    cpSync(src, dst, { recursive: true, force: true });
    console.log(`Copied ${sub} -> ${dst}`);
  } else {
    console.warn(`Skipped missing folder: ${src}`);
  }
}

console.log('Done. (public/local-assets/ is git-ignored and stays local only.)');
