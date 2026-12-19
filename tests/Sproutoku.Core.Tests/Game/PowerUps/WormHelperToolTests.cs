using Sproutoku.Core.Gardens.Solving;

namespace Sproutoku.Core.Tests.Game.PowerUps;

public class WormHelperToolTests {
    // Rows 00111 / 11111 / 33122 / 33344 / 33444; its logic steps were worked out with a reference copy of the solver.
    private static readonly Puzzle Garden = Puzzle.Create(TestGardens.ValidRegions(), TestGardens.ValidSolution());

    private static Board MarkedAt(params Cell[] cells) =>
        cells.Aggregate(Board.Start(Garden), (board, cell) => board.ToggleMark(cell));

    // Garden 20 as a tester played it (#136). Beds 000122 / 011112 / 011222 / 311222 / 341455 / 344445; bed 2 runs from E1 down to D3 and F4.
    private static readonly Puzzle Garden20 = Puzzle.Create(
        TestGardens.Regions("000122", "011112", "011222", "311222", "341455", "344445"),
        [new(0, 1), new(1, 3), new(2, 5), new(3, 0), new(5, 2), new(4, 4)]);

    // The tester's ✕ marks when the Worm gave its hint about row 2. All of them are correct.
    private static Board Garden20Board() => new Cell[] {
        new(0, 0), new(0, 3), new(0, 4), new(0, 5),
        new(1, 0), new(1, 1), new(1, 2),
        new(2, 0),
        new(3, 5),
        new(4, 1), new(4, 2),
        new(5, 4),
    }.Aggregate(Board.Start(Garden20), (board, cell) => board.ToggleMark(cell));

    [Fact]
    public void OnAFreshGarden_TheWormGivesTheFirstStep() {
        var hint = WormHelperTool.HintFor(Board.Start(Garden));

        // Bed 0 (Soil) only has cells in row 1, so the rest of row 1 can't hold a plant.
        Assert.NotNull(hint);
        Assert.Equal($"{BedNames.For(0)} only has open cells in row 1. Rule out the other beds there.", hint.Message);
        Assert.Equal([0], hint.NamedRows);
        Assert.Empty(hint.NamedColumns);
        Assert.Equal([new Cell(0, 2), new Cell(0, 3), new Cell(0, 4)], hint.RuleOuts);
        Assert.Empty(hint.Plants);
        Assert.Equal([new Cell(0, 0), new Cell(0, 1), new Cell(0, 2), new Cell(0, 3), new Cell(0, 4)], hint.Focus);
    }

    [Fact]
    public void StepsAlreadyOnTheBoard_AreSkipped() {
        var hint = WormHelperTool.HintFor(MarkedAt(new(0, 2), new(0, 3), new(0, 4)));

        Assert.NotNull(hint);
        Assert.Equal($"{BedNames.For(2)} only has open cells in row 3. Rule out the other beds there.", hint.Message);
        Assert.Equal([new Cell(2, 0), new Cell(2, 1), new Cell(2, 2)], hint.RuleOuts);
    }

    [Fact]
    public void OnlyCellsNotYetMarked_GetPreviewMarks() {
        var hint = WormHelperTool.HintFor(MarkedAt(new Cell(0, 2)));

        Assert.NotNull(hint);
        Assert.Equal([new Cell(0, 3), new Cell(0, 4)], hint.RuleOuts);
    }

    [Fact]
    public void AWouldStarveHint_RulesOutOneCell_AndTheNextHintGivesTheOther() {
        var board = MarkedAt(new(0, 2), new(0, 3), new(0, 4), new(2, 0), new(2, 1), new(2, 2));

        // Soil's open cells are A1 and B1. A plant on A2 or B2 would touch both, but the hint is one cell: A2 first, in reading order.
        var first = WormHelperTool.HintFor(board);
        Assert.NotNull(first);
        Assert.Equal(Technique.WouldStarve, first.Step.Technique);
        Assert.Equal($"A plant on A2 would touch all of {BedNames.For(0)}'s remaining cells. Rule it out.", first.Message);
        Assert.Equal([1], first.NamedRows); // Only A2 is named, so only column A and row 2 are darkened.
        Assert.Equal([0], first.NamedColumns);
        Assert.Equal([new Cell(1, 0)], first.RuleOuts);
        Assert.Equal([new Cell(0, 0), new Cell(0, 1), new Cell(1, 0)], first.Focus);

        var second = WormHelperTool.HintFor(board.RevealEmpty(new Cell(1, 0)));
        Assert.NotNull(second);
        Assert.Equal($"A plant on B2 would touch all of {BedNames.For(0)}'s remaining cells. Rule it out.", second.Message);
        Assert.Equal([new Cell(1, 1)], second.RuleOuts);
    }

    [Fact]
    public void AWouldStarveHint_GivesACellThatBlocksInOneWay_First() {
        var hint = WormHelperTool.HintFor(Garden20Board());

        // Row 2's open cells are D2, E2 and F2. E3 touches all three; D3 blocks them in three different ways, so it waits for the next hint.
        Assert.NotNull(hint);
        Assert.Equal(Technique.WouldStarve, hint.Step.Technique);
        Assert.Equal("A plant on E3 would touch all of row 2's remaining cells. Rule it out.", hint.Message);
        Assert.Equal([new Cell(2, 4)], hint.RuleOuts);
        Assert.Equal([1, 2], hint.NamedRows); // Row 2 and E3.
        Assert.Equal([4], hint.NamedColumns);
    }

    [Fact]
    public void AWouldStarveHint_CallsOutASharedBed_WhenTheWaysDiffer() {
        var board = Garden20Board().RevealEmpty(new Cell(2, 4)); // E3, as applying the first hint does.

        var hint = WormHelperTool.HintFor(board);

        // F2 is in the same bed as D3: the hint that looked wrong while the rest of that bed was dimmed (#136).
        Assert.NotNull(hint);
        Assert.Equal(
            $"A plant on D3 would block all of row 2's remaining cells. D3 is in {BedNames.For(2)}, which also has a cell in row 2. Rule it out.",
            hint.Message);
        Assert.Equal([new Cell(2, 3)], hint.RuleOuts);
    }

    [Fact]
    public void ACorrectMark_CountsAsAFact() {
        // (0,1) is Soil but not its plant, so the ✕ is right: Soil now has only (0,0) left.
        // Without trusting the ✕, the worm would have said "Soil only has open cells in row 1" instead.
        var hint = WormHelperTool.HintFor(MarkedAt(new Cell(0, 1)));

        Assert.NotNull(hint);
        Assert.Equal($"{BedNames.For(0)} has only one cell left for a plant: A1.", hint.Message);
        Assert.Equal([new Cell(0, 0)], hint.Plants);
        Assert.Contains(new Cell(0, 1), hint.Focus); // The whole bed is lit, including the ✕.
    }

    [Fact]
    public void AWrongMark_TheStepDoesntTouch_IsLeftAlone() {
        var hint = WormHelperTool.HintFor(MarkedAt(new Cell(0, 0)));

        Assert.NotNull(hint);
        Assert.Equal([new Cell(0, 2), new Cell(0, 3), new Cell(0, 4)], hint.RuleOuts);
        Assert.Empty(hint.WrongMarks);
    }

    [Fact]
    public void AWrongMark_TheStepProvesWrong_IsCalledOut() {
        var board = MarkedAt(
            new(0, 2), new(0, 3), new(0, 4),
            new(2, 0), new(2, 1), new(2, 2),
            new(1, 0), new(1, 1),
            new(2, 3),
            new(2, 4));

        var hint = WormHelperTool.HintFor(board);

        Assert.NotNull(hint);
        Assert.Equal($"{BedNames.For(2)} has only one cell left for a plant: E3. Your ✕ there is a mistake.", hint.Message);
        Assert.Equal([2], hint.NamedRows);
        Assert.Equal([4], hint.NamedColumns);
        Assert.Equal([new Cell(2, 4)], hint.Plants);
        Assert.Equal([new Cell(2, 4)], hint.WrongMarks);
    }

    [Fact]
    public void APlant_RulesOutItsRowColumnAndNeighbors() {
        var hint = WormHelperTool.HintFor(Board.Start(Garden).TryPlant(new Cell(0, 0)).Board);

        Assert.NotNull(hint);
        Assert.Equal("No other plant can share a row or column with the plant on A1, or touch it. Rule those cells out.", hint.Message);
        Assert.Equal([0], hint.NamedRows);
        Assert.Equal([0], hint.NamedColumns);
        Assert.Equal(
            [new(0, 1), new(0, 2), new(0, 3), new(0, 4), new(1, 0), new(1, 1), new(2, 0), new(3, 0), new(4, 0)],
            hint.RuleOuts);
        Assert.Equal(new Cell(0, 0), hint.Focus[0]);
    }

    [Fact]
    public void APlantsBed_IsItsOwnHint_AfterItsLinesAndNeighbors() {
        var board = Board.Start(Garden).TryPlant(new Cell(1, 2)).Board;

        var lines = WormHelperTool.HintFor(board);
        Assert.NotNull(lines);
        Assert.Equal("No other plant can share a row or column with the plant on C2, or touch it. Rule those cells out.", lines.Message);
        Assert.DoesNotContain(new Cell(0, 4), lines.RuleOuts); // E1 is ruled out only by the bed.

        foreach (var cell in lines.RuleOuts) {
            board = board.RevealEmpty(cell);
        }

        var bed = WormHelperTool.HintFor(board);
        Assert.NotNull(bed);
        Assert.Equal($"{BedNames.For(1)} already has its plant on C2. Rule out its other cells.", bed.Message);
        Assert.Equal([new Cell(0, 4)], bed.RuleOuts);
    }

    [Fact]
    public void AFinishedGarden_GetsNoHint() {
        var board = Garden.Solution.Aggregate(Board.Start(Garden), (current, cell) => current.TryPlant(cell).Board);

        Assert.Null(WormHelperTool.HintFor(board));
    }
}
