namespace Sproutoku.Core.Tests.Game.PowerUps;

public class PowerUpSupplyTests {
    [Fact]
    public void ANewPlayersShed_HoldsThreeOfEach_AndAtMostFive() {
        Assert.Equal(5, PowerUpSupply.Max);
        Assert.Equal(new PowerUpSupply(Seedling: 3, Worm: 3, Water: 3), PowerUpSupply.Starting);
    }

    [Fact]
    public void Counts_CanBeReadByPowerUp() {
        var supply = new PowerUpSupply(Seedling: 1, Worm: 2, Water: 3);

        Assert.Equal(1, supply[PowerUp.Seedling]);
        Assert.Equal(2, supply[PowerUp.Worm]);
        Assert.Equal(3, supply[PowerUp.Water]);
    }

    [Fact]
    public void Spending_TakesOneOfThatPowerUpOnly() {
        var supply = new PowerUpSupply(Seedling: 1, Worm: 2, Water: 3);

        Assert.Equal(new PowerUpSupply(1, 1, 3), supply.Spend(PowerUp.Worm));
        Assert.Equal(new PowerUpSupply(0, 2, 3), supply.Spend(PowerUp.Seedling));
        Assert.Equal(new PowerUpSupply(1, 2, 2), supply.Spend(PowerUp.Water));
        Assert.Equal(new PowerUpSupply(1, 2, 3), supply); // The original doesn't change.
    }

    [Fact]
    public void Spending_WithNoneLeft_Throws() {
        var supply = new PowerUpSupply(Seedling: 0, Worm: 2, Water: 2);

        Assert.False(supply.Has(PowerUp.Seedling));
        Assert.Throws<InvalidOperationException>(() => supply.Spend(PowerUp.Seedling));
    }

    [Fact]
    public void AShed_IsValid_OnlyWithCountsFromNoneToTheMost() {
        Assert.True(PowerUpSupply.IsValid(PowerUpSupply.Starting));
        Assert.True(PowerUpSupply.IsValid(new PowerUpSupply(0, 0, 0)));
        Assert.True(PowerUpSupply.IsValid(new PowerUpSupply(PowerUpSupply.Max, PowerUpSupply.Max, PowerUpSupply.Max)));
        Assert.False(PowerUpSupply.IsValid(new PowerUpSupply(0, -1, 0)));
        Assert.False(PowerUpSupply.IsValid(new PowerUpSupply(0, 0, PowerUpSupply.Max + 1)));
        Assert.False(PowerUpSupply.IsValid(null));
    }
}
