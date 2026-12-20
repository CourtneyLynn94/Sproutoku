using Sproutoku.Core.Game.Boards;

namespace Sproutoku.Core.Game.Tools;

/// <summary>
/// The Rake: clears every ✕ the player placed (see <see cref="Board.ClearMarks"/>). Revealed cells, plants and wilts stay.
/// It's a tool, but an unlimited one, so it isn't kept in the shed.
/// </summary>
public static class RakeTool {
    /// <summary>
    /// What the player calls it in messages.
    /// </summary>
    public const string Name = "Rake";

    /// <summary>
    /// Its label on the tool shelf, short enough for a small button.
    /// </summary>
    public const string ShelfLabel = Name;

    /// <summary>
    /// Whether the rake has anything to clear: a ✕ the player placed, on a garden that isn't over.
    /// </summary>
    public static bool CanRake(Board board) {
        ArgumentNullException.ThrowIfNull(board);
        return !board.IsFinished && board.CountOf(CellState.Marked) > 0;
    }
}
