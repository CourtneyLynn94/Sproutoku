using Sproutoku.Core.Game.Boards;
using Sproutoku.Core.Game.Levels;
using Sproutoku.Core.Game.Tools;
using Sproutoku.Core.Gardens.Generation;
using System.Text.Json;

namespace Sproutoku.Core.Game.Saving;

/// <summary>
/// Where a game picks up: the level, its board, and the player's tool shed.
/// </summary>
public sealed record ResumePoint(LevelGarden Garden, Board Board) {
    public ToolShed Shed { get; init; } = ToolShed.NewPlayer;

    /// <summary>
    /// True if a tool from the shed was used on this board, so it can't be flawless.
    /// </summary>
    public bool UsedShedTool { get; init; }
}

/// <summary>
/// Everything needed to put the player back where they left off: the level, that garden's board, and the garden's fingerprint.
/// The garden itself isn't saved; the level number builds it again, and the fingerprint checks it's still the same garden.
/// </summary>
public sealed record GameSave(int Version,
                              int Level,
                              int StartingSuns,
                              int SunsLeft,
                              string Cells,
                              string? GardenFingerprint = null,
                              ToolShed? Shed = null,
                              bool UsedShedTool = false) {
    /// <summary>
    /// Bump this when the save format changes.
    /// 3: the save holds its garden's fingerprint, so a board only restores onto the garden it was played on.
    /// 4: Shed is the player's tool shed, carried through every garden, not one garden's own count.
    /// Version 1 and 2 saves keep their level but not their board; version 3 saves keep their board but start the shed over. Other versions are ignored.
    /// </summary>
    public const int CurrentVersion = 4;

    public static GameSave From(int level, Board board, ToolShed? shed = null, bool usedShedTool = false) {
        ArgumentNullException.ThrowIfNull(board);
        return new GameSave(CurrentVersion, level, board.StartingSuns, board.SunsLeft, board.CellsToText(), GardenLikeness.Fingerprint(board.Puzzle), shed, usedShedTool);
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>
    /// Reads a save, or returns null if there is none, it can't be read, or it's a version this game doesn't know.
    /// A version 1 or 2 save keeps its level but loses its board: previously a level number meant a different garden, so Resume starts that level fresh.
    /// </summary>
    public static GameSave? FromJson(string? json) {
        if (string.IsNullOrWhiteSpace(json)) {
            return null;
        }

        try {
            var save = JsonSerializer.Deserialize<GameSave>(json);
            return save?.Version switch {
                CurrentVersion => save,
                // Before version 4, Shed was one garden's own count, refilled every garden, so the shed starts over.
                3 => save with { Version = CurrentVersion, Shed = null },
                // Saves from before fingerprints can't show whether their garden changed since,
                // so they keep their level but not their board, and Resume starts that level fresh.
                1 or 2 => save with { Version = CurrentVersion, Cells = "", GardenFingerprint = null, Shed = null },
                _ => null,
            };
        }
        catch (JsonException) {
            return null;
        }
    }

    /// <summary>
    /// Where to pick up. Without a usable save, Garden 1 from the start.
    /// A failed garden starts fresh (Try again was the only choice), and a solved one moves on to the next level.
    /// If the saved board no longer fits its garden (for example after an update changed it), the player keeps their level and it starts fresh.
    /// The shed comes back whichever way the garden picks up; a missing or broken one starts over with what a new player has.
    /// </summary>
    public static ResumePoint Resume(GameSave? save) {
        if (save is null || save.Level < 1) {
            var first = GardenLevels.ForLevel(1);
            return new ResumePoint(first, first.Start());
        }

        var shed = ToolShed.IsValid(save.Shed) ? save.Shed! : ToolShed.NewPlayer;
        var garden = GardenLevels.ForLevel(save.Level);

        // A board only restores onto the garden it was played on. If an update changed this level's garden, it starts fresh.
        if (save.GardenFingerprint != garden.Fingerprint || Board.TryRestore(garden.Puzzle, save.Cells, save.StartingSuns, save.SunsLeft) is not { } board) {
            return new ResumePoint(garden, garden.Start()) { Shed = shed };
        }

        if (board.IsOutOfSun) {
            return new ResumePoint(garden, board.Restart()) { Shed = shed };
        }

        if (board.IsSolved) {
            var next = GardenLevels.ForLevel(save.Level + 1);
            return new ResumePoint(next, next.Start()) { Shed = shed };
        }

        return new ResumePoint(garden, board) { Shed = shed, UsedShedTool = save.UsedShedTool };
    }
}
