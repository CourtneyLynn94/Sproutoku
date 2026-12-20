namespace Sproutoku.Core.Tests.Game.Tools;

public class RakeToolTests {
    private static readonly Puzzle Garden = Puzzle.Create(TestGardens.ValidRegions(), TestGardens.ValidSolution());

    [Fact]
    public void TheRake_HasTheNameThePlayerSees() {
        Assert.Equal("Rake", RakeTool.Name);
        Assert.Equal("Rake", RakeTool.ShelfLabel);
    }

    [Fact]
    public void TheRake_HasSomethingToClear_OnlyWithAMarkThePlayerPlaced() {
        var board = Board.Start(Garden);
        var cell = new Cell(0, 4);

        Assert.False(RakeTool.CanRake(board));
        Assert.True(RakeTool.CanRake(board.ToggleMark(cell)));
        Assert.False(RakeTool.CanRake(board.RevealEmpty(cell))); // A revealed cell isn't the player's ✕.
    }
}
