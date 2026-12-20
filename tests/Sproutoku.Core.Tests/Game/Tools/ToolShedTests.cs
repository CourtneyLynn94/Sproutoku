namespace Sproutoku.Core.Tests.Game.Tools;

public class ToolShedTests {
    [Fact]
    public void ANewPlayersShed_HoldsThreeOfEach_AndAtMostFive() {
        Assert.Equal(5, ToolShed.Max);
        Assert.Equal(new ToolShed(Seedling: 3, Worm: 3, Water: 3), ToolShed.NewPlayer);
    }

    [Fact]
    public void Counts_CanBeReadByTool() {
        var shed = new ToolShed(Seedling: 1, Worm: 2, Water: 3);

        Assert.Equal(1, shed[ShedTool.Seedling]);
        Assert.Equal(2, shed[ShedTool.Worm]);
        Assert.Equal(3, shed[ShedTool.Water]);
    }

    [Fact]
    public void Spending_TakesOneOfThatToolOnly() {
        var shed = new ToolShed(Seedling: 1, Worm: 2, Water: 3);

        Assert.Equal(new ToolShed(1, 1, 3), shed.Spend(ShedTool.Worm));
        Assert.Equal(new ToolShed(0, 2, 3), shed.Spend(ShedTool.Seedling));
        Assert.Equal(new ToolShed(1, 2, 2), shed.Spend(ShedTool.Water));
        Assert.Equal(new ToolShed(1, 2, 3), shed); // The original doesn't change.
    }

    [Fact]
    public void Spending_WithNoneLeft_Throws() {
        var shed = new ToolShed(Seedling: 0, Worm: 2, Water: 2);

        Assert.False(shed.Has(ShedTool.Seedling));
        Assert.Throws<InvalidOperationException>(() => shed.Spend(ShedTool.Seedling));
    }

    [Fact]
    public void ARewardGoes_ToTheToolWithFewest_TiesInTrayOrder() {
        Assert.Equal(ShedTool.Worm, new ToolShed(Seedling: 3, Worm: 1, Water: 2).NextReward);
        Assert.Equal(ShedTool.Seedling, ToolShed.NewPlayer.NextReward);
        Assert.Equal(ShedTool.Water, new ToolShed(ToolShed.Max, ToolShed.Max, ToolShed.Max - 1).NextReward);
        Assert.Null(new ToolShed(ToolShed.Max, ToolShed.Max, ToolShed.Max).NextReward);
    }

    [Fact]
    public void Adding_GivesOneMoreOfThatToolOnly_UpToTheMost() {
        Assert.Equal(new ToolShed(3, 4, 3), ToolShed.NewPlayer.Add(ShedTool.Worm));
        Assert.Throws<InvalidOperationException>(() => new ToolShed(0, ToolShed.Max, 0).Add(ShedTool.Worm));
    }

    [Fact]
    public void EachTool_HasTheNameThePlayerSees() {
        Assert.Equal("Seedling", ShedTool.Seedling.Name());
        Assert.Equal("Seedlings", ShedTool.Seedling.Name(2));
        Assert.Equal("Worms", ShedTool.Worm.Name(3));
        Assert.Equal("Watering Can", ShedTool.Water.Name());
        Assert.Equal("Watering Cans", ShedTool.Water.Name(2));
    }

    [Fact]
    public void TheShelf_ShowsShortLabels() {
        Assert.Equal("Seedling", ShedTool.Seedling.ShelfLabel());
        Assert.Equal("Worm", ShedTool.Worm.ShelfLabel());
        Assert.Equal("Water", ShedTool.Water.ShelfLabel());
    }

    [Fact]
    public void AShed_IsValid_OnlyWithCountsFromNoneToTheMost() {
        Assert.True(ToolShed.IsValid(ToolShed.NewPlayer));
        Assert.True(ToolShed.IsValid(new ToolShed(0, 0, 0)));
        Assert.True(ToolShed.IsValid(new ToolShed(ToolShed.Max, ToolShed.Max, ToolShed.Max)));
        Assert.False(ToolShed.IsValid(new ToolShed(0, -1, 0)));
        Assert.False(ToolShed.IsValid(new ToolShed(0, 0, ToolShed.Max + 1)));
        Assert.False(ToolShed.IsValid(null));
    }
}
