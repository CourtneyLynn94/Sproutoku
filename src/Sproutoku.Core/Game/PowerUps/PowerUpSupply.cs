namespace Sproutoku.Core.Game.PowerUps;

/// <summary>
/// The counted power-ups. The Garden rake isn't one: it's an unlimited tool.
/// </summary>
public enum PowerUp {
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
/// The tool shed: how many of each power-up the player has. It's the one true count, carried through every garden:
/// a new garden and Try again don't refill it, only rewards do.
/// </summary>
public sealed record PowerUpSupply(int Seedling, int Worm, int Water) {
    /// <summary>
    /// The most the shed holds of each power-up, so expert players can't hoard.
    /// </summary>
    public const int Max = 5;

    /// <summary>
    /// What a new player's shed holds, and what Reset all progress puts back: three of each.
    /// </summary>
    public static PowerUpSupply Starting { get; } = new(Seedling: 3, Worm: 3, Water: 3);

    public int this[PowerUp powerUp] => powerUp switch {
        PowerUp.Seedling => Seedling,
        PowerUp.Worm => Worm,
        PowerUp.Water => Water,
        _ => throw new ArgumentOutOfRangeException(nameof(powerUp), powerUp, "Not a power-up."),
    };

    public bool Has(PowerUp powerUp) => this[powerUp] > 0;

    /// <summary>
    /// The supply with one fewer of a power-up. Throws if there are none left.
    /// </summary>
    public PowerUpSupply Spend(PowerUp powerUp) {
        if (!Has(powerUp)) {
            throw new InvalidOperationException($"No {powerUp} left to spend.");
        }

        return powerUp switch {
            PowerUp.Seedling => this with { Seedling = Seedling - 1 },
            PowerUp.Worm => this with { Worm = Worm - 1 },
            _ => this with { Water = Water - 1 },
        };
    }

    /// <summary>
    /// False for a shed that can't happen in play, such as a corrupted save with negative counts or more than the most it holds.
    /// </summary>
    public static bool IsValid(PowerUpSupply? supply) =>
        supply is { Seedling: >= 0 and <= Max, Worm: >= 0 and <= Max, Water: >= 0 and <= Max };
}
