// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;

public static class SalesTraining
{
    public const int MaxLevel = 5;
    public const decimal LevelCost = 1000;

    public static bool Train(StoreState store, EmployeeData employee)
    {
        if (employee.TrainingLevel is < 0 or >= MaxLevel || store.Cash < LevelCost) return false;
        store.Cash -= LevelCost;
        store.TrainingExpense += LevelCost;
        store.RecordToday().Training += LevelCost;
        employee.TrainingLevel++;
        return true;
    }

    public static double AssistedChance(double chance, decimal shelfPrice, decimal? rivalPrice, int level, double patience, CustomerMood mood)
    {
        if (level < 2 || mood == CustomerMood.Disappointed || rivalPrice is not { } rival || rival <= 0 || shelfPrice <= rival) return chance;
        var premium = shelfPrice - rival;
        var skill = Math.Min(level, MaxLevel) - 1;
        var comfortablePremium = Math.Min(10m + skill * 8m, rival * (.045m + skill * .0325m));
        if (premium >= comfortablePremium) return chance;
        var headroom = 1 - (double)(premium / comfortablePremium);
        var trust = mood == CustomerMood.Happy ? .68 + .32 * Math.Clamp(patience, 0, 1) : .40 + .25 * Math.Clamp(patience, 0, 1);
        var lift = (.09 + .085 * skill) * headroom * trust;
        return chance + (1 - chance) * lift;
    }
}
