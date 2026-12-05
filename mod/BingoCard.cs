using System;
using System.Collections.Generic;
using System.Linq;

namespace FH_Bingo
{
    /// <summary>
    /// A single cell on the bingo card. Pure data — no Unity references.
    /// </summary>
    public class BingoCell
    {
        public int Index { get; set; }
        public string Name { get; set; } = "";
        public bool Marked { get; set; }
        public bool IsFree { get; set; }
    }

    /// <summary>
    /// A bingo card: 5x5 grid of cells with a FREE center.
    /// </summary>
    public class BingoCard
    {
        public int Size { get; set; } = 5;
        public List<BingoCell> Cells { get; set; } = new();
        public int DaubedCount => Cells.Count(c => c.Marked);
    }

    /// <summary>
    /// Card generation, marking, and win-line checking logic.
    /// Pure logic — no Unity references.
    /// </summary>
    public static class CardGenerator
    {
        /// <summary>
        /// Generate a size×size bingo card from names.
        /// Odd sizes get a FREE center cell (always marked). Even sizes have
        /// no FREE cell — every cell is a regular name cell.
        /// </summary>
        public static BingoCard GenerateCard(int size, List<string> names, uint seed)
        {
            if (size < 3 || size > 7)
                throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be between 3 and 7.");

            int total = size * size;
            bool hasFree = (size % 2 == 1);
            int needed = hasFree ? total - 1 : total;

            if (names.Count < needed)
                throw new ArgumentException($"Need at least {needed} names for a {size}×{size} card.", nameof(names));

            var rng = new SeededRng(seed);
            var shuffled = new List<string>(names);

            // Fisher-Yates shuffle
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = rng.Next(0, i + 1);
                var tmp = shuffled[i];
                shuffled[i] = shuffled[j];
                shuffled[j] = tmp;
            }

            var cells = new List<BingoCell>();
            int nameIdx = 0;
            int freeIndex = hasFree ? total / 2 : -1; // center for odd sizes

            for (int i = 0; i < total; i++)
            {
                if (i == freeIndex)
                {
                    cells.Add(new BingoCell
                    {
                        Index = i,
                        Name = "FREE",
                        Marked = true,
                        IsFree = true
                    });
                }
                else
                {
                    cells.Add(new BingoCell
                    {
                        Index = i,
                        Name = shuffled[nameIdx++],
                        Marked = false,
                        IsFree = false
                    });
                }
            }

            return new BingoCard { Size = size, Cells = cells };
        }

        /// <summary>
        /// Returns all completed winning lines (rows, columns, diagonals).
        /// A line is complete when every cell is marked or FREE.
        /// </summary>
        public static List<List<int>> GetCompletedLines(BingoCard card)
        {
            var completed = new List<List<int>>();
            int s = card.Size;

            // Rows
            for (int r = 0; r < s; r++)
            {
                var line = new List<int>();
                for (int c = 0; c < s; c++) line.Add(r * s + c);
                if (line.All(idx => card.Cells[idx].Marked || card.Cells[idx].IsFree))
                    completed.Add(line);
            }

            // Columns
            for (int c = 0; c < s; c++)
            {
                var line = new List<int>();
                for (int r = 0; r < s; r++) line.Add(r * s + c);
                if (line.All(idx => card.Cells[idx].Marked || card.Cells[idx].IsFree))
                    completed.Add(line);
            }

            // Diagonals
            var diag1 = new List<int>();
            var diag2 = new List<int>();
            for (int i = 0; i < s; i++)
            {
                diag1.Add(i * s + i);
                diag2.Add(i * s + (s - 1 - i));
            }
            if (diag1.All(idx => card.Cells[idx].Marked || card.Cells[idx].IsFree))
                completed.Add(diag1);
            if (diag2.All(idx => card.Cells[idx].Marked || card.Cells[idx].IsFree))
                completed.Add(diag2);

            return completed;
        }

        /// <summary>
        /// Toggle the marked state of a cell. FREE cells cannot be unmarked.
        /// Returns a new card with the updated cell.
        /// </summary>
        public static BingoCard ToggleCell(BingoCard card, int index)
        {
            var cell = card.Cells[index];
            if (cell.IsFree) return card;

            var nextCells = new List<BingoCell>(card.Cells);
            nextCells[index] = new BingoCell
            {
                Index = cell.Index,
                Name = cell.Name,
                Marked = !cell.Marked,
                IsFree = cell.IsFree
            };

            return new BingoCard
            {
                Size = card.Size,
                Cells = nextCells
            };
        }

        /// <summary>
        /// Clear all marks (FREE cells stay marked).
        /// </summary>
        public static BingoCard ClearMarks(BingoCard card)
        {
            var nextCells = new List<BingoCell>(card.Cells);
            for (int i = 0; i < nextCells.Count; i++)
            {
                var c = nextCells[i];
                if (!c.IsFree)
                    nextCells[i] = new BingoCell
                    {
                        Index = c.Index,
                        Name = c.Name,
                        Marked = false,
                        IsFree = c.IsFree
                    };
            }

            return new BingoCard { Size = card.Size, Cells = nextCells };
        }
    }

    /// <summary>
    /// Simple deterministic RNG seeded from a uint.
    /// </summary>
    public sealed class SeededRng
    {
        private uint _state;

        public SeededRng(uint seed)
        {
            _state = seed == 0 ? 1u : seed;
        }

        public double NextDouble()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (_state & 0x7fffffff) / 2147483648.0;
        }

        public int Next(int minInclusive, int maxExclusive)
        {
            if (minInclusive >= maxExclusive) return minInclusive;
            return minInclusive + (int)(NextDouble() * (maxExclusive - minInclusive));
        }
    }
}
