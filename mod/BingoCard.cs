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
        public int? GameId { get; set; }
        public string Name { get; set; } = "";
        public string LatinName { get; set; } = "";
        public string TexturePath { get; set; } = "";
        public string SizeRequirement { get; set; } = "";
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
        /// Compatibility overload for callers that only have display names.
        /// Odd sizes get a FREE center cell; even sizes have no FREE cell.
        /// </summary>
        public static BingoCard GenerateCard(int size, List<string> names, uint seed)
        {
            var fish = new List<FishAsset>();
            for (int i = 0; i < names.Count; i++)
                fish.Add(new FishAsset(i + 1, names[i], string.Empty, string.Empty));
            return GenerateCard(size, fish, seed);
        }

        /// <summary>
        /// Generates a card from local game fish assets. Each cell retains its
        /// game id and texture path so the UI can display the matching art.
        /// </summary>
        public static BingoCard GenerateCard(int size, List<FishAsset> fish, uint seed, bool requireSize = false)
        {
            if (size < 3 || size > 7)
                throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be between 3 and 7.");

            int total = size * size;
            bool hasFree = (size % 2 == 1);
            int needed = hasFree ? total - 1 : total;

            // In size mode the objective is the pair (game fish id, size),
            // so different sizes of the same fish can share a card.
            var objectives = new List<(FishAsset fish, FishSizeVariant variant)>();
            var seen = new HashSet<string>();
            foreach (var entry in fish)
            {
                if (requireSize)
                {
                    foreach (var variant in entry.SizeVariants)
                    {
                        string key = entry.GameId + ":" + variant.Index;
                        if (seen.Add(key)) objectives.Add((entry, variant));
                    }
                }
                else if (seen.Add(entry.GameId.ToString())) objectives.Add((entry, null));
            }
            if (objectives.Count < needed)
                throw new ArgumentException($"Need at least {needed} unique objectives for a {size}×{size} card.", nameof(fish));

            var rng = new SeededRng(seed);
            // Fisher-Yates over unique objectives keeps seeded cards repeatable.
            for (int i = objectives.Count - 1; i > 0; i--)
            {
                int j = rng.Next(0, i + 1);
                var tmp = objectives[i];
                objectives[i] = objectives[j];
                objectives[j] = tmp;
            }

            var cells = new List<BingoCell>();
            int fishIndex = 0;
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
                    var objective = objectives[fishIndex++];
                    var entry = objective.fish;
                    var variant = objective.variant;
                    cells.Add(new BingoCell
                    {
                        Index = i,
                        GameId = entry.GameId,
                        Name = entry.Name,
                        LatinName = entry.LatinName,
                        TexturePath = variant != null ? variant.TexturePath : entry.TexturePath,
                        SizeRequirement = variant != null ? variant.Name : string.Empty,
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
            nextCells[index] = CloneCell(cell, !cell.Marked);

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
                    nextCells[i] = CloneCell(c, false);
            }

            return new BingoCard { Size = card.Size, Cells = nextCells };
        }

        private static BingoCell CloneCell(BingoCell cell, bool marked)
        {
            return new BingoCell
            {
                Index = cell.Index,
                GameId = cell.GameId,
                Name = cell.Name,
                LatinName = cell.LatinName,
                TexturePath = cell.TexturePath,
                SizeRequirement = cell.SizeRequirement,
                Marked = marked,
                IsFree = cell.IsFree
            };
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
