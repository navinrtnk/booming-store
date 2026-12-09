// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;

/// <summary>Bounded snapshots: a new edit invalidates redo; oldest entries are dropped in O(1).</summary>
public sealed class StoreHistory(int capacity = 80)
{
    private readonly LinkedList<EditSnapshot> _undo = new();
    private readonly LinkedList<EditSnapshot> _redo = new();
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool CanUndoWithCash(StoreState current) => CanRestore(_undo, current);
    public bool CanRedoWithCash(StoreState current) => CanRestore(_redo, current);
    internal EditHistorySave? Capture() => CanUndo || CanRedo ? new(
        _undo.Select(entry => entry.Json).ToArray(), _redo.Select(entry => entry.Json).ToArray()) : null;
    internal void Restore(EditHistorySave saved)
    {
        static void RestoreList(LinkedList<EditSnapshot> list, string[] entries)
        {
            foreach (var json in entries)
            {
                var state = StoreState.Parse(json);
                list.AddLast(new EditSnapshot(json, state.Cash, state.WageExpense - state.WagesPayable + state.RentTotalPaid));
            }
        }
        Clear();
        RestoreList(_undo, saved.Undo);
        RestoreList(_redo, saved.Redo);
    }

    private static bool CanRestore(LinkedList<EditSnapshot> entries, StoreState current) =>
        entries.Last is { Value: var snapshot } && snapshot.Cash >= PaidSince(snapshot, current);

    private static decimal PaidSince(EditSnapshot snapshot, StoreState current) =>
        current.WageExpense - current.WagesPayable + current.RentTotalPaid - snapshot.PaidOverhead;

    private sealed record EditSnapshot(string Json, decimal Cash, decimal PaidOverhead)
    {
        public static EditSnapshot Capture(StoreState state) =>
            new(state.Serialize(false), state.Cash, state.WageExpense - state.WagesPayable + state.RentTotalPaid);
    }
    public void Record(StoreState state)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _undo.AddLast(EditSnapshot.Capture(state));
        if (_undo.Count > capacity) _undo.RemoveFirst();
        _redo.Clear();
    }
    public StoreState Undo(StoreState state) => Restore(_undo, _redo, state);
    public StoreState Redo(StoreState state) => Restore(_redo, _undo, state);
    private static StoreState Restore(LinkedList<EditSnapshot> from, LinkedList<EditSnapshot> to, StoreState current)
    {
        if (from.Last is not { Value: var snapshot } || !CanRestore(from, current)) return current;
        var restored = StoreState.Parse(snapshot.Json);
        to.AddLast(EditSnapshot.Capture(current));
        var availableCash = restored.Cash - PaidSince(snapshot, current);
        current.Finances.RestoreLayout(restored.Finances);
        restored.Finances = current.Finances;
        restored.WorldHours = current.WorldHours;
        restored.Market = current.Market;
        restored.Cash = availableCash;
        restored.WageExpense = current.WageExpense;
        restored.DayWages = current.DayWages;
        restored.WagesPayable = current.WagesPayable;
        restored.RentBilledThroughDay = current.RentBilledThroughDay;
        restored.RentPayable = current.RentPayable;
        restored.RentTotalPaid = current.RentTotalPaid;
        foreach (var (employee, latest) in restored.Employees.Zip(current.Employees))
        {
            employee.ShiftHours = latest.ShiftHours;
            employee.PaidQuarters = latest.PaidQuarters;
            employee.X = latest.X;
            employee.Z = latest.Z;
        }
        Payroll.PayArrears(restored);
        BuildingRent.PayArrears(restored);
        from.RemoveLast();
        return restored;
    }
    public void Clear() { _undo.Clear(); _redo.Clear(); }
}
