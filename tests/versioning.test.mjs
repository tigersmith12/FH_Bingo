import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import {
  classifyBranch,
  formatDisplayVersion,
  formatLineVersion,
  nextVersion,
  parseAnyVersion,
  validatePrBase,
  validatePrTitle,
  validateTag,
  validateVersionSync,
  writeRepoVersion
} from '../scripts/check-naming.mjs';

test('display versions map to valid SemVer and a version line', () => {
  assert.equal(formatDisplayVersion(0, 1, 1), '0.01.001');
  assert.equal(formatLineVersion(0, 1), 'v0.01');
  assert.deepEqual(parseAnyVersion('v0.01.001'), {
    major: 0,
    minor: 1,
    patch: 1,
    semver: '0.1.1',
    display: '0.01.001',
    line: 'v0.01'
  });
  assert.deepEqual(parseAnyVersion('0.1.1'), parseAnyVersion('v0.01.001'));
  assert.equal(parseAnyVersion('0.01.001'), null);
  assert.equal(parseAnyVersion('v0.001.001'), null);
});

test('branch classification accepts version lines, workspace branches, and optional typed branches', () => {
  for (const branch of [
    'main',
    'v0.01',
    'arena/bf4051e5-ai-workspace-template',
    'feat/v0.01.xxx-add-a-capability',
    'fix/v0.01.012-handle-empty-input',
    'release/v0.01.xxx-prepare-a-release'
  ]) {
    assert.equal(classifyBranch(branch).valid, true, branch);
  }
  for (const branch of ['feature', 'v0.01.001', 'unknown/v0.01.xxx-change', 'feat/v0.01.xxx-UpperCase']) {
    assert.equal(classifyBranch(branch).valid, false, branch);
  }
});

test('PR title, workspace branch, PR base, and version line must agree', () => {
  const version = parseAnyVersion('0.1.1');
  const arenaBranch = classifyBranch('arena/session-sample');
  const pr = validatePrTitle('[v0.01.001] feat: add a capability', arenaBranch, version);
  assert.equal(pr.valid, true);
  assert.equal(validatePrBase('v0.01', pr).valid, true);
  assert.equal(validatePrBase('main', pr).valid, false);
  assert.equal(validatePrBase('main', pr, { allowMain: true }).valid, true);
  assert.equal(validatePrBase('v0.02', pr).valid, false);
  assert.equal(validatePrTitle('[v0.01.xxx] feat: unresolved slot', arenaBranch, version).valid, false);
  assert.equal(validatePrTitle('[v0.01.002] feat: wrong slot', arenaBranch, version).valid, false);
});

test('typed branch must match PR type and line', () => {
  const version = parseAnyVersion('0.1.2');
  const branch = classifyBranch('fix/v0.01.002-handle-a-case');
  assert.equal(validatePrTitle('[v0.01.002] fix: handle a case', branch, version).valid, true);
  assert.equal(validatePrTitle('[v0.01.002] feat: handle a case', branch, version).valid, false);
  assert.equal(validatePrTitle('[v0.02.002] fix: handle a case', branch, version).valid, false);
});

test('version slots advance once per PR and roll to the next line after .999', () => {
  assert.equal(nextVersion('0.1.1'), '0.1.2');
  assert.equal(nextVersion('v0.01.998'), '0.1.999');
  assert.equal(nextVersion('v0.01.999'), '0.2.1');
  assert.throws(() => nextVersion('0.1.1000'), /PR slot/);
});

test('release tags must match the current version', () => {
  const version = parseAnyVersion('0.1.1');
  assert.equal(validateTag('v0.01.001', version).valid, true);
  assert.equal(validateTag('v0.01.002', version).valid, false);
  assert.equal(validateTag('v0.01.1000', version).valid, false);
});

test('version setter updates package and lock files together', (t) => {
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), 'version-check-'));
  t.after(() => fs.rmSync(tempDir, { recursive: true, force: true }));
  fs.writeFileSync(path.join(tempDir, 'package.json'), JSON.stringify({ name: 'sample', version: '0.1.1' }));
  fs.writeFileSync(path.join(tempDir, 'package-lock.json'), JSON.stringify({
    name: 'sample',
    version: '0.1.1',
    packages: { '': { name: 'sample', version: '0.1.1' } }
  }));

  writeRepoVersion('v0.02.001', tempDir);
  const errors = [];
  const parsed = validateVersionSync(errors, tempDir);
  assert.equal(parsed.display, '0.02.001');
  assert.deepEqual(errors, []);
  assert.equal(JSON.parse(fs.readFileSync(path.join(tempDir, 'package.json'), 'utf8')).version, '0.2.1');
});
