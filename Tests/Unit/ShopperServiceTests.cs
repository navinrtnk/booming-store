// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using Xunit;

namespace BoomingStore.Tests;

public class ShopperServiceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void ScreenViewingSpotsFollowItsRotatedFrontAndCanBeShared(int rotation)
    {
        var tv = Fixtures.Item("tv43");
        tv.Rotation = rotation;
        var store = Fixtures.Shop(tv);
        var nav = new ShopNavigation();
        nav.Rebuild(store);
        var first = nav.ViewProduct(store, tv, new(0, 0, -3))!.Value;
        var second = nav.ViewProduct(store, tv, new(1, 0, -3), point => point.DistanceTo(first) >= .62f)!.Value;
        var front = Vector3.Back.Rotated(Vector3.Up, Mathf.DegToRad(rotation));
        Assert.True(first.DistanceTo(second) >= .62f);
        Assert.True((first - tv.Position).Normalized().Dot(front) > .59f);
        Assert.True((second - tv.Position).Normalized().Dot(front) > .59f);
    }

    [Fact]
    public void StockWaitLowersMoraleAndReassuranceCanRecoverIt()
    {
        var morale = new CustomerMorale();
        morale.Advance(70, true, waitingForStock: true);
        Assert.Equal(CustomerMood.Neutral, morale.Mood);
        morale.Reassure();
        Assert.Equal(CustomerMood.Happy, morale.Mood);
        morale.Advance(66, true, waitingForStock: true);
        Assert.True(morale.ReadyToLeave);
    }

    [Fact]
    public void TrainingImprovesOnlyPlausibleSalesAndDependsOnMood()
    {
        Assert.Equal(.35, SalesTraining.AssistedChance(.35, 510, 500, 1, 1, CustomerMood.Happy));
        Assert.True(SalesTraining.AssistedChance(.35, 510, 500, 2, 1, CustomerMood.Happy) > .35);
        var neutral = SalesTraining.AssistedChance(.25, 520, 500, 5, .65, CustomerMood.Neutral);
        var happy = SalesTraining.AssistedChance(.25, 520, 500, 5, 1, CustomerMood.Happy);
        Assert.True(happy > neutral && neutral > .25);
        Assert.Equal(.25, SalesTraining.AssistedChance(.25, 520, 500, 2, 1, CustomerMood.Happy));
        Assert.Equal(.01, SalesTraining.AssistedChance(.01, 600, 500, 5, 1, CustomerMood.Happy));
        Assert.Equal(.25, SalesTraining.AssistedChance(.25, 520, 500, 5, 1, CustomerMood.Disappointed));
    }

    [Fact]
    public void TrainingChargesEachLevelOnceAndPersistsTheExpense()
    {
        var state = new StoreState { Cash = 5500 };
        var employee = new EmployeeData { Role = EmployeeRole.Sales, Summoned = false };
        state.Employees.Add(employee);
        for (var i = 1; i <= 5; i++)
        {
            Assert.True(SalesTraining.Train(state, employee));
            Assert.Equal(i, employee.TrainingLevel);
            Assert.Equal(5500m - i * SalesTraining.LevelCost, state.Cash);
        }
        Assert.False(SalesTraining.Train(state, employee));
        Assert.False(SalesTraining.Train(state, new EmployeeData()));
        var loaded = StoreState.Parse(state.Serialize());
        Assert.Equal(5, loaded.Employees.Single().TrainingLevel);
        Assert.Equal(5000, loaded.TrainingExpense);
    }

    [Fact]
    public void PersonalOfferChangesOnlyOneCartLineAndPreservesTheShelfPrice()
    {
        var television = Fixtures.Item("tv43");
        var speaker = Fixtures.Item("speaker", 2);
        var shop = Fixtures.Shop(television, speaker);
        var trade = new StoreTrading(shop);
        Assert.True(trade.TryReserve(1, television));
        Assert.True(trade.TryReserve(1, speaker));
        Assert.True(trade.TryApplyCourtesyOffer(1));
        Assert.False(trade.TryApplyCourtesyOffer(1));
        Assert.Equal(515.55m, trade.CartValue(1));
        Assert.Equal(449, television.Price);
        var receipt = trade.Checkout(1)!;
        Assert.Equal(426.55m, receipt.Lines[0].Price);
        Assert.Equal(89, receipt.Lines[1].Price);
        Assert.Equal(270, receipt.Lines[0].Cost);
        Assert.Equal(439, StoreTrading.CourtesyPrice(449, 439));
        Assert.Equal(449, StoreTrading.CourtesyPrice(449, 475));
    }

    [Fact]
    public void PriorSalesEmployeesKeepBasicTrainingWithoutAnotherCharge()
    {
        var state = new StoreState();
        state.Employees.Add(new() { Role = EmployeeRole.Sales, Summoned = false });
        var loaded = StoreState.Parse(state.Serialize());
        Assert.Equal(1, loaded.Employees.Single().TrainingLevel);
        Assert.Equal(0, loaded.TrainingExpense);
        Assert.Equal(state.Cash, loaded.Cash);
    }
}
