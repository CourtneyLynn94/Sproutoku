namespace Sproutoku.Core.Game.Tools;

/// <summary>
/// The tools kept in the shed and counted. The Rake is a tool too, but it's unlimited and isn't kept in the shed.
/// </summary>
public enum ShedTool {
    /// <summary>
    /// Plants one correct seedling.
    /// </summary>
    Seedling,

    /// <summary>
    /// The worm shows where to look next and explains why.
    /// </summary>
    Worm,

    /// <summary>
    /// Reveals a few cells where nothing can grow.
    /// </summary>
    Water,
}

/// <summary>
/// Each shed tool's names as the player sees them, kept on the tool's own class.
/// </summary>
public static class ShedToolNames {
    /// <summary>
    /// Its label on the tool shelf: "Water" for the watering can.
    /// </summary>
    public static string ShelfLabel(this ShedTool tool) => tool switch {
        ShedTool.Seedling => SeedlingTool.ShelfLabel,
        ShedTool.Worm => WormHelperTool.ShelfLabel,
        _ => WateringCanTool.ShelfLabel,
    };

    /// <summary>
    /// What messages call it: "Watering Can", or "Watering Cans" for more than one.
    /// </summary>
    public static string Name(this ShedTool tool, int count = 1) => (tool, count == 1) switch {
        (ShedTool.Seedling, true) => SeedlingTool.Name,
        (ShedTool.Seedling, false) => SeedlingTool.PluralName,
        (ShedTool.Worm, true) => WormHelperTool.Name,
        (ShedTool.Worm, false) => WormHelperTool.PluralName,
        (_, true) => WateringCanTool.Name,
        _ => WateringCanTool.PluralName,
    };
}

/// <summary>
/// The tool shed: how many of each tool the player has. It's the one true count, carried through every garden:
/// a new garden and Try again don't refill it, only rewards do.
/// </summary>
public sealed record ToolShed(int Seedling, int Worm, int Water) {
    /// <summary>
    /// The most the shed holds of each tool, so expert players can't hoard.
    /// </summary>
    public const int Max = 5;

    /// <summary>
    /// What a new player's shed holds, and what Reset all progress puts back: three of each.
    /// </summary>
    public static ToolShed NewPlayer { get; } = new(Seedling: 3, Worm: 3, Water: 3);

    public int this[ShedTool tool] => tool switch {
        ShedTool.Seedling => Seedling,
        ShedTool.Worm => Worm,
        ShedTool.Water => Water,
        _ => throw new ArgumentOutOfRangeException(nameof(tool), tool, "Not a shed tool."),
    };

    public bool Has(ShedTool tool) => this[tool] > 0;

    /// <summary>
    /// The tool a reward goes to: the one the player has fewest of, with ties going in tray order (Seedling, Worm, Water).
    /// Null when the shed holds the most it can of every tool, so a reward adds nothing.
    /// </summary>
    public ShedTool? NextReward {
        get {
            var fewest = Enum.GetValues<ShedTool>().MinBy(candidate => this[candidate]);
            return this[fewest] < Max ? fewest : null;
        }
    }

    /// <summary>
    /// The shed with one more of a tool. Throws if it already holds the most it can.
    /// </summary>
    public ToolShed Add(ShedTool tool) {
        if (this[tool] >= Max) {
            throw new InvalidOperationException($"The shed already holds {Max} {tool.Name(Max)}.");
        }

        return tool switch {
            ShedTool.Seedling => this with { Seedling = Seedling + 1 },
            ShedTool.Worm => this with { Worm = Worm + 1 },
            _ => this with { Water = Water + 1 },
        };
    }

    /// <summary>
    /// The shed with one fewer of a tool. Throws if there are none left.
    /// </summary>
    public ToolShed Spend(ShedTool tool) {
        if (!Has(tool)) {
            throw new InvalidOperationException($"No {tool} left to spend.");
        }

        return tool switch {
            ShedTool.Seedling => this with { Seedling = Seedling - 1 },
            ShedTool.Worm => this with { Worm = Worm - 1 },
            _ => this with { Water = Water - 1 },
        };
    }

    /// <summary>
    /// False for a shed that can't happen in play, such as a corrupted save with negative counts or more than the most it holds.
    /// </summary>
    public static bool IsValid(ToolShed? shed) =>
        shed is { Seedling: >= 0 and <= Max, Worm: >= 0 and <= Max, Water: >= 0 and <= Max };
}
