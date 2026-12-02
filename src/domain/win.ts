import type { Card, CardCell } from './types.ts';

export interface WinningLine {
  readonly kind: 'row' | 'col' | 'diag';
  readonly index: number;
  readonly cells: readonly number[];
}

export function isDaubed(cell: CardCell): boolean {
  return cell.speciesId === null || cell.marked;
}

export function toggleCellMark(card: Card, index: number): Card {
  const cell = card.cells[index];
  if (!cell || cell.speciesId === null) {
    return card;
  }
  const nextCells = card.cells.map((c, i) => (i === index ? { ...c, marked: !c.marked } : c));
  return { ...card, cells: nextCells };
}

export function clearCardMarks(card: Card): Card {
  const nextCells = card.cells.map((c) => (c.speciesId === null ? c : { ...c, marked: false }));
  return { ...card, cells: nextCells };
}

export function winningLines(card: Card): WinningLine[] {
  const { cells, settings } = card;
  const { size } = settings;
  const lines: WinningLine[] = [];

  for (let r = 0; r < size; r++) {
    const indices: number[] = [];
    let all = true;
    for (let c = 0; c < size; c++) {
      const idx = r * size + c;
      indices.push(idx);
      const cell = cells[idx];
      if (!cell || !isDaubed(cell)) all = false;
    }
    if (all) lines.push({ kind: 'row', index: r, cells: indices });
  }

  for (let c = 0; c < size; c++) {
    const indices: number[] = [];
    let all = true;
    for (let r = 0; r < size; r++) {
      const idx = r * size + c;
      indices.push(idx);
      const cell = cells[idx];
      if (!cell || !isDaubed(cell)) all = false;
    }
    if (all) lines.push({ kind: 'col', index: c, cells: indices });
  }

  const mainDiag: number[] = [];
  let mainAll = true;
  for (let i = 0; i < size; i++) {
    const idx = i * size + i;
    mainDiag.push(idx);
    const cell = cells[idx];
    if (!cell || !isDaubed(cell)) mainAll = false;
  }
  if (mainAll) lines.push({ kind: 'diag', index: 0, cells: mainDiag });

  const antiDiag: number[] = [];
  let antiAll = true;
  for (let i = 0; i < size; i++) {
    const idx = i * size + (size - 1 - i);
    antiDiag.push(idx);
    const cell = cells[idx];
    if (!cell || !isDaubed(cell)) antiAll = false;
  }
  if (antiAll) lines.push({ kind: 'diag', index: 1, cells: antiDiag });

  return lines;
}

export function isBlackout(card: Card): boolean {
  return card.cells.length > 0 && card.cells.every(isDaubed);
}

export function daubedCount(card: Card): { daubed: number; total: number } {
  let daubed = 0;
  for (const cell of card.cells) {
    if (isDaubed(cell)) daubed++;
  }
  return { daubed, total: card.cells.length };
}
