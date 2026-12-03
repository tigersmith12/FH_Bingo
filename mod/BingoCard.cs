using System;
using System.Collections.Generic;
using System.Linq;

namespace FH_BingoMod;

/// <summary>
/// Port of the web stack's card generation / marking logic.
/// Generates a bingo card from a pool of catalog species ids,
/// with RNG-seeded shuffling, win-line detection, and blackout.
/// </summary>
public class BingoCard
{
    public int Size { get; init; }
    public CardScope Scope { get; init; }
    public uint Seed { get; init; }
    public List<BingoCell> Cells { get; init; } = new();
    public DateTime GeneratedAt { get; init; } = DateTime.UtcNow;

    public bool IsBlackout => Cells.All(c => c.IsFree || c.Marked);
    public int DaubedCount => Cells.Count(c => c.Marked);
    public int TotalCount => Cells.Count;
}

public class BingoCell
{
    public int Index { get; init; }
    public int? SpeciesId { get; init; } // null = FREE centre on odd sizes
    public int? MapId { get; init; }     // optional map scope filter
    public int? SizeVariant { get; init; } // 0..4 = Tiny..Trophy
    public bool Marked { get; set; }
    public bool IsFree => SpeciesId is null;
}

public static class CardGenerator
{
    private static readonly int[] Sizes = { 3, 4, 5, 6, 7 };

    /// <summary>
    /// Generate a bingo card from a pool of species ids.
    /// Odd sizes get a FREE centre cell that is always daubed.
    /// </summary>
    public static BingoCard GenerateCard(int size, List<int> pool, uint seed, CardScope scope)
    {
        if (!Sizes.Contains(size))
            throw new ArgumentOutOfRangeException(nameof(size), size, "Supported sizes: 3, 4, 5, 6, 7");

        var required = RequiredSpeciesCount(size);
        if (pool.Count < required)
            throw new InvalidOperationException(
                $"Pool has {pool.Count} entries but {required} are required for a {size}x{size} card.");

        var rng = new SeededRng(seed);
        var shuffled = pool.OrderBy(_ => rng.NextDouble()).ToList();

        var cells = new List<BingoCell>();
        var freeIndex = -1;

        if (size % 2 == 1)
        {
            // Odd size: centre cell is FREE
            freeIndex = (size * size) / 2;
        }

        int poolIdx = 0;
        for (int i = 0; i < size * size; i++)
        {
            if (i == freeIndex)
            {
                cells.Add(new BingoCell { Index = i, SpeciesId = null, Marked = true });
            }
            else
            {
                var speciesId = shuffled[poolIdx++];
                cells.Add(new BingoCell
                {
                    Index = i,
                    SpeciesId = speciesId,
                    Marked = false,
                    SizeVariant = rng.Next(0, 5), // Tiny..Trophy
                });
            }
        }

        return new BingoCard
        {
            Size = size,
            Scope = scope,
            Seed = seed,
            Cells = cells,
        };
    }

    /// <summary>
    /// Number of non-FREE cells needed for a card of the given size.
    /// </summary>
    public static int RequiredSpeciesCount(int size)
    {
        var total = size * size;
        return (size % 2 == 1) ? total - 1 : total;
    }

    /// <summary>
    /// Winning lines: rows, columns, and the two diagonals.
    /// FREE centre counts toward line completion.
    /// </summary>
    public static List<List<int>> WinningLines(int size)
    {
        var lines = new List<List<int>>();

        // Rows
        for (int r = 0; r < size; r++)
        {
            var line = new List<int>();
            for (int c = 0; c < size; c++) line.Add(r * size + c);
            lines.Add(line);
        }

        // Columns
        for (int c = 0; c < size; c++)
        {
            var line = new List<int>();
            for (int r = 0; r < size; r++) line.Add(r * size + c);
            lines.Add(line);
        }

        // Diagonals
        var diag1 = new List<int>();
        var diag2 = new List<int>();
        for (int i = 0; i < size; i++)
        {
            diag1.Add(i * size + i);
            diag2.Add(i * size + (size - 1 - i));
        }
        lines.Add(diag1);
        lines.Add(diag2);

        return lines;
    }

    /// <summary>
    /// Returns all completed winning lines on the card.
    /// A line is complete when every cell is marked or FREE.
    /// </summary>
    public static List<List<int>> GetCompletedLines(BingoCard card)
    {
        var completed = new List<List<int>>();
        foreach (var line in WinningLines(card.Size))
        {
            if (line.All(idx => card.Cells[idx].Marked || card.Cells[idx].IsFree))
                completed.Add(line);
        }
        return completed;
    }

    /// <summary>
    /// Toggle the mark on a cell. FREE cells cannot be unmarked.
    /// </summary>
    public static BingoCard ToggleCell(BingoCard card, int index)
    {
        var cell = card.Cells[index];
        if (cell.IsFree) return card;

        var nextCells = new List<BingoCell>(card.Cells);
        nextCells[index] = new BingoCell
        {
            Index = cell.Index,
            SpeciesId = cell.SpeciesId,
            MapId = cell.MapId,
            SizeVariant = cell.SizeVariant,
            Marked = !cell.Marked,
        };

        return new BingoCard
        {
            Size = card.Size,
            Scope = card.Scope,
            Seed = card.Seed,
            Cells = nextCells,
            GeneratedAt = card.GeneratedAt,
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
                    SpeciesId = c.SpeciesId,
                    MapId = c.MapId,
                    SizeVariant = c.SizeVariant,
                    Marked = false,
                };
        }

        return new BingoCard
        {
            Size = card.Size,
            Scope = card.Scope,
            Seed = card.Seed,
            Cells = nextCells,
            GeneratedAt = card.GeneratedAt,
        };
    }

    /// <summary>
    /// Auto-mark cells whose SpeciesId is in the caught set.
    /// Returns the number of newly-marked cells.
    /// </summary>
    public static (BingoCard Card, int MarkedCount) AutoMarkCells(
        BingoCard card, HashSet<int> caughtCatalogIds)
    {
        var nextCells = new List<BingoCell>(card.Cells);
        int marked = 0;

        for (int i = 0; i < nextCells.Count; i++)
        {
            var c = nextCells[i];
            if (c.Marked || c.IsFree || c.SpeciesId is null) continue;
            if (caughtCatalogIds.Contains(c.SpeciesId.Value))
            {
                marked++;
                nextCells[i] = new BingoCell
                {
                    Index = c.Index,
                    SpeciesId = c.SpeciesId,
                    MapId = c.MapId,
                    SizeVariant = c.SizeVariant,
                    Marked = true,
                };
            }
        }

        return (new BingoCard
        {
            Size = card.Size,
            Scope = card.Scope,
            Seed = card.Seed,
            Cells = nextCells,
            GeneratedAt = card.GeneratedAt,
        }, marked);
    }
}

/// <summary>
/// Simple xorshift RNG seeded from a uint, deterministic across runs.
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
