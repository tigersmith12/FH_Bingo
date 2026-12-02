import assert from 'node:assert/strict';
import test from 'node:test';
import { generateCard } from '../src/domain/card.ts';
import { clearCardMarks, daubedCount, isBlackout, isDaubed, toggleCellMark, winningLines } from '../src/domain/win.ts';

function make3x3() {
  return generateCard({ size: 3, pool: [1, 2, 3, 4, 5, 6, 7, 8], seed: 42, scope: { kind: 'global' } });
}

test('FREE centre is always daubed and cannot be unmarked', () => {
  const card = make3x3();
  assert.equal(isDaubed(card.cells[4]), true);
  const toggled = toggleCellMark(card, 4);
  assert.equal(toggled, card);
});

test('toggleCellMark flips marked state on non-FREE cells and clearCardMarks resets them', () => {
  let card = make3x3();
  assert.deepEqual(daubedCount(card), { daubed: 1, total: 9 });
  card = toggleCellMark(card, 0);
  assert.equal(card.cells[0].marked, true);
  assert.deepEqual(daubedCount(card), { daubed: 2, total: 9 });
  card = clearCardMarks(card);
  assert.equal(card.cells[0].marked, false);
  assert.deepEqual(daubedCount(card), { daubed: 1, total: 9 });
});

test('winningLines detects rows, columns, and diagonals (using FREE centre)', () => {
  let card = make3x3();
  // Complete middle row (indices 3, 4(FREE), 5)
  card = toggleCellMark(card, 3);
  card = toggleCellMark(card, 5);
  const lines = winningLines(card);
  assert.equal(lines.length, 1);
  assert.equal(lines[0].kind, 'row');
  assert.equal(lines[0].index, 1);
  assert.equal(isBlackout(card), false);
});

test('isBlackout is true only when every cell is daubed', () => {
  let card = make3x3();
  for (let i = 0; i < 9; i++) {
    card = toggleCellMark(card, i);
  }
  assert.equal(isBlackout(card), true);
  // 3 rows + 3 cols + 2 diags = 8 lines
  assert.equal(winningLines(card).length, 8);
});
