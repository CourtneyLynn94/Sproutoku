using Sproutoku.Core.Game.Levels;

namespace Sproutoku.Core.Game.Tools;

/// <summary>
/// What finishing a garden earned for the tool shed: why (its tier and whether it was flawless),
/// which tools were added, and how many didn't fit because the shed was full.
/// </summary>
public sealed record ShedReward(GardenTier Tier, bool Flawless, IReadOnlyList<ShedTool> Added, int Missed) {
    /// <summary>
    /// What a flawless garden earns: a level garden graded Medium or harder, with no mistakes and no tool from the shed used.
    /// </summary>
    public const int ForFlawless = 1;

    public const int ForHard = 1;
    public const int ForSuperHard = 2;

    /// <summary>
    /// A garden that earned nothing.
    /// </summary>
    public static ShedReward None { get; } = new(GardenTier.Normal, Flawless: false, Added: [], Missed: 0);

    /// <summary>
    /// True if the garden earned anything, even if the shed was too full to take it.
    /// </summary>
    public bool IsEarned => Added.Count + Missed > 0;

    /// <summary>
    /// What finishing a garden of this tier earns, flawless or not.
    /// </summary>
    public static int ForTier(GardenTier tier) => tier switch {
        GardenTier.Hard => ForHard,
        GardenTier.SuperHard => ForSuperHard,
        _ => 0,
    };
}
