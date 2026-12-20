using Sproutoku.Core.Game.Boards;
using Sproutoku.Core.Gardens.Puzzles;
using Sproutoku.Core.Gardens.Solving;

namespace Sproutoku.Core.Game.Tools;

/// <summary>
/// One Worm hint: the next step, shown more than told.
/// <see cref="Message"/> is one short line: the step's <see cref="Text"/>, plus a call-out while a ✕ it proves wrong is still on the board;
/// <see cref="Focus"/> are the cells the step is about (the rest of the board is dimmed);
/// <see cref="Plants"/> and <see cref="RuleOuts"/> are what Apply changes;
/// <see cref="WrongMarks"/> are ✕ marks this step proves wrong;
/// <see cref="NamedRows"/> and <see cref="NamedColumns"/> are the rows and columns the message names, by index.
/// </summary>
public sealed record WormHint(
    LogicStep Step,
    string Text,
    IReadOnlyList<Cell> Focus,
    IReadOnlyList<Cell> Plants,
    IReadOnlyList<Cell> RuleOuts,
    IReadOnlyList<Cell> WrongMarks,
    IReadOnlyList<int> NamedRows,
    IReadOnlyList<int> NamedColumns) {

    /// <summary>
    /// What the note says. The mistake call-out goes away once the player clears that ✕ (or the hint plants over it).
    /// </summary>
    public string Message => WrongMarks.Count > 0 ? $"{Text} Your ✕ there is a mistake." : Text;

    /// <summary>
    /// What's still left of this hint on the board: plants not yet grown and rule-outs not yet marked.
    /// Null once the player has done all of it, or the garden is over. The message stays as it was.
    /// </summary>
    public WormHint? LeftToDo(Board board) {
        if (board.IsFinished) return null;

        var plants = Plants.Where(cell => board[cell] != CellState.Planted).ToList();
        var ruleOuts = RuleOuts.Where(cell => board[cell] == CellState.Empty).ToList();
        if (plants.Count == 0 && ruleOuts.Count == 0) return null;

        var wrongMarks = plants.Where(cell => board[cell] == CellState.Marked).ToList();
        return this with { Plants = plants, RuleOuts = ruleOuts, WrongMarks = wrongMarks };
    }
}

/// <summary>
/// The Worm's thinking. It only uses what the player can see: the bed shapes, the board's facts and the player's correct ✕ marks.
/// It never peeks at the answer; a ✕ the next step proves wrong is called out in that hint.
/// </summary>
public static class WormHelperTool {
    /// <summary>
    /// What the player calls it in messages.
    /// </summary>
    public const string Name = "Worm";
    public const string PluralName = "Worms";

    /// <summary>
    /// Its label on the tool shelf, short enough for a small button.
    /// </summary>
    public const string ShelfLabel = Name;

    // The ways a plant on one cell rules out another, in the order the Worm explains them: lines first, then beds, then touching.
    private enum BlockWay {
        SameRow,
        SameColumn,
        SameBed,
        Touching,
    }

    private static readonly BlockWay[] BlockWays = Enum.GetValues<BlockWay>();

    /// <summary>
    /// The next step for this board, or null if the garden is over or there's nothing left to work out.
    /// </summary>
    public static WormHint? HintFor(Board board) {
        ArgumentNullException.ThrowIfNull(board);
        if (board.IsFinished) return null;

        foreach (var step in LogicSolver.Solve(FactsWithCorrectMarks(board)).Steps) {
            // What the step would change on the player's board: plants not yet grown, and rule-outs not yet marked.
            var plants = step.Plants.Where(cell => board[cell] != CellState.Planted).ToList();
            var ruleOuts = step.RuledOut.Where(cell => board[cell] == CellState.Empty).ToList();
            if (plants.Count == 0 && ruleOuts.Count == 0) continue;

            // A plant's rule-outs come as two hints: first its row, column and touching cells, then the rest of its bed.
            if (step.Technique == Technique.PlantRulesOut) {
                var plant = step.Reasons[0];
                var linesAndNeighbors = ruleOuts.Where(cell => SharesALineOrTouches(plant, cell)).ToList();
                if (linesAndNeighbors.Count > 0) {
                    ruleOuts = linesAndNeighbors;
                }
            }

            // A "would starve" step comes one cell at a time, so the player can find the others the same way.
            if (step.Technique == Technique.WouldStarve) {
                ruleOuts = [SimplestBlocker(board.Puzzle, ruleOuts, step.Reasons)];
            }

            // A plant this step proves, sitting under a ✕: that ✕ is a mistake.
            var wrongMarks = plants.Where(cell => board[cell] == CellState.Marked).ToList();

            // The cells the step is about: the area for "only one cell left", otherwise the cells that explain it; plus what changes.
            var why = step.Technique == Technique.OnlyCellLeft
                ? step.Areas.SelectMany(area => CellsOf(board.Puzzle, area))
                : step.Reasons;
            var focus = why.Concat(plants).Concat(ruleOuts).Distinct().ToList();

            var (rows, columns) = NamedLines(step, ruleOuts);
            return new WormHint(step, Describe(board.Puzzle, step, ruleOuts), focus, plants, ruleOuts, wrongMarks, rows, columns);
        }

        return null;
    }

    // The board's facts, plus every ✕ the player got right, so hints follow the board the player sees.
    // Solving from the facts alone proves where every plant grows (no peeking at the answer); a ✕ anywhere else is correct.
    // ✕ marks on proven plants are mistakes and stay unknown.
    // If the facts alone can't finish the garden, no ✕ is trusted.
    internal static GardenFacts FactsWithCorrectMarks(Board board) {
        var facts = GardenFacts.From(board);
        var proven = LogicSolver.Solve(facts);
        if (!proven.IsSolved) return facts;

        var plants = proven.Plants.ToHashSet();
        for (int row = 0; row < board.Size; row++) {
            for (int column = 0; column < board.Size; column++) {
                var cell = new Cell(row, column);
                if (board[cell] == CellState.Marked && !plants.Contains(cell)) {
                    facts = facts.WithNoPlant(cell);
                }
            }
        }

        return facts;
    }

    // One short line per kind of step. Cells and lines use the board's labels: columns A, B, C…, rows 1, 2, 3…, cells like B5.
    private static string Describe(Puzzle puzzle, LogicStep step, List<Cell> ruleOuts) {
        var beds = step.Areas.Where(area => area.Kind == AreaKind.Bed).ToList();
        var lines = step.Areas.Where(area => area.Kind != AreaKind.Bed).ToList();

        switch (step.Technique) {
            case Technique.PlantRulesOut: {
                var plant = step.Reasons[0];
                return ruleOuts.Any(cell => SharesALineOrTouches(plant, cell))
                    ? $"No other plant can share a row or column with the plant on {plant.Label}, or touch it. Rule those cells out."
                    : $"{BedNames.For(puzzle.RegionAt(plant))} already has its plant on {plant.Label}. Rule out its other cells.";
            }

            case Technique.OnlyCellLeft: {
                var area = step.Areas[0];
                string cell = step.Plants[0].Label;
                return area.Kind == AreaKind.Bed
                    ? $"{AreaName(area)} has only one cell left for a plant: {cell}."
                    : $"Only one cell left in {AreaName(area)} for a plant: {cell}.";
            }

            case Technique.BedsFillLines:
                return $"{Beds(beds, "and")} only {(beds.Count == 1 ? "has" : "have")} open cells in {Lines(lines)}. Rule out the other beds there.";

            case Technique.LinesFillBeds:
                return beds.Count == 1
                    ? $"Every open cell in {Lines(lines)} is {AreaName(beds[0])}. Rule out {AreaName(beds[0])}'s other cells."
                    : $"Every open cell in {Lines(lines)} is {Beds(beds, "or")}. Rule out their other cells.";

            default:
                return WouldStarveText(puzzle, step.Areas[0], step.Reasons, ruleOuts[0]);
        }
    }

    // "A plant on E3 would touch all of row 2's remaining cells. Rule it out."
    // When the cell blocks them in mixed ways, a shared bed is called out: it's the one reason a dimmed board doesn't show.
    private static string WouldStarveText(Puzzle puzzle, Area area, IReadOnlyList<Cell> open, Cell blocker) {
        string name = AreaName(area);
        var shared = SharedWay(puzzle, blocker, open);
        string text = $"A plant on {blocker.Label} would {(shared is { } way ? Verb(puzzle, way, blocker) : "block")} all of {name}'s remaining cells.";

        int sameBed = open.Count(cell => FirstWay(puzzle, blocker, cell) == BlockWay.SameBed);
        if (shared is null && sameBed > 0) {
            string cells = sameBed == 1 ? "a cell" : "cells";
            text += $" {blocker.Label} is in {BedNames.For(puzzle.RegionAt(blocker))}, which also has {cells} in {name}.";
        }

        return $"{text} Rule it out.";
    }

    // The cell a "would starve" hint rules out: one that blocks every open cell in a single way comes first
    // (a shared row or column, then a shared bed, then touching), then one that takes mixed ways; ties go in reading order.
    private static Cell SimplestBlocker(Puzzle puzzle, List<Cell> blockers, IReadOnlyList<Cell> open) =>
        blockers.OrderBy(cell => SharedWay(puzzle, cell, open) is { } way ? (int)way : BlockWays.Length).First();

    // The first way a plant on this cell would block every open cell, or null if it takes more than one way.
    private static BlockWay? SharedWay(Puzzle puzzle, Cell plant, IReadOnlyList<Cell> open) {
        foreach (var way in BlockWays) {
            if (open.All(cell => BlocksBy(puzzle, way, plant, cell))) return way;
        }

        return null;
    }

    // The first way a plant on one cell blocks another.
    private static BlockWay FirstWay(Puzzle puzzle, Cell plant, Cell other) => BlockWays.First(way => BlocksBy(puzzle, way, plant, other));

    private static bool BlocksBy(Puzzle puzzle, BlockWay way, Cell plant, Cell other) => way switch {
        BlockWay.SameRow => plant.Row == other.Row,
        BlockWay.SameColumn => plant.Column == other.Column,
        BlockWay.SameBed => puzzle.RegionAt(plant) == puzzle.RegionAt(other),
        _ => plant.Touches(other),
    };

    private static string Verb(Puzzle puzzle, BlockWay way, Cell plant) => way switch {
        BlockWay.SameRow => "share a row with",
        BlockWay.SameColumn => "share a column with",
        BlockWay.SameBed => $"share the {BedNames.For(puzzle.RegionAt(plant))} bed with",
        _ => "touch",
    };

    // Whether a cell shares the plant's row or column, or touches it (diagonals too).
    private static bool SharesALineOrTouches(Cell plant, Cell cell) =>
        cell.Row == plant.Row
        || cell.Column == plant.Column
        || (Math.Abs(cell.Row - plant.Row) <= 1 && Math.Abs(cell.Column - plant.Column) <= 1);

    // The rows and columns the message names: its rows and columns, plus the row and column of each cell it names (B5 names column B and row 5).
    // Matches Describe, so the app can darken just those labels.
    private static (List<int> Rows, List<int> Columns) NamedLines(LogicStep step, List<Cell> ruleOuts) {
        List<Cell> cells = step.Technique switch {
            Technique.PlantRulesOut => [step.Reasons[0]],
            Technique.OnlyCellLeft => [step.Plants[0]],
            Technique.WouldStarve => ruleOuts,
            _ => [],
        };

        var rows = step.Areas.Where(area => area.Kind == AreaKind.Row).Select(area => area.Index)
            .Concat(cells.Select(cell => cell.Row))
            .Distinct().Order().ToList();
        var columns = step.Areas.Where(area => area.Kind == AreaKind.Column).Select(area => area.Index)
            .Concat(cells.Select(cell => cell.Column))
            .Distinct().Order().ToList();

        return (rows, columns);
    }

    private static IEnumerable<Cell> CellsOf(Puzzle puzzle, Area area) {
        for (int row = 0; row < puzzle.Size; row++) {
            for (int column = 0; column < puzzle.Size; column++) {
                var cell = new Cell(row, column);
                bool inside = area.Kind switch {
                    AreaKind.Row => row == area.Index,
                    AreaKind.Column => column == area.Index,
                    _ => puzzle.RegionAt(cell) == area.Index,
                };

                if (inside) yield return cell;
            }
        }
    }

    // "Sand", "row 3", "column B".
    private static string AreaName(Area area) => area.Kind switch {
        AreaKind.Row => $"row {Cell.RowLabel(area.Index)}",
        AreaKind.Column => $"column {Cell.ColumnLabel(area.Index)}",
        _ => BedNames.For(area.Index),
    };

    // "Sand", "Sand and Moss", "Sand, Moss and Clay" (or "or").
    private static string Beds(List<Area> beds, string joiner) => Join(beds.Select(AreaName), joiner);

    // "row 3", "rows 2 and 4", "columns A, C and E".
    private static string Lines(List<Area> lines) {
        bool rows = lines[0].Kind == AreaKind.Row;
        string labels = Join(lines.Select(line => rows ? Cell.RowLabel(line.Index) : Cell.ColumnLabel(line.Index)), "and");
        string kind = rows ? "row" : "column";

        return lines.Count == 1 ? $"{kind} {labels}" : $"{kind}s {labels}";
    }

    // "A", "A and B", "A, B and C" (or "or").
    private static string Join(IEnumerable<string> names, string joiner) {
        var list = names.ToList();
        return list.Count == 1 ? list[0] : $"{string.Join(", ", list.Take(list.Count - 1))} {joiner} {list[^1]}";
    }
}
