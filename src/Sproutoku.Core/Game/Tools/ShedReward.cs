namespace Sproutoku.Core.Game.Tools;

/// <summary>
/// What finishing a garden earned for the tool shed: why, which tools were added, and how many didn't fit because the shed was full.
/// </summary>
public sealed record ShedReward(bool Flawless, IReadOnlyList<ShedTool> Added, int Missed) {
    /// <summary>
    /// A garden that earned nothing.
    /// </summary>
    public static ShedReward None { get; } = new(Flawless: false, Added: [], Missed: 0);

    /// <summary>
    /// True if the garden earned anything, even if the shed was too full to take it.
    /// </summary>
    public bool IsEarned => Added.Count + Missed > 0;
}
