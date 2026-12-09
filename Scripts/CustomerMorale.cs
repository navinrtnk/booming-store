// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
namespace BoomingStore;
public enum CustomerMood { Happy, Neutral, Disappointed }
/// <summary>Unscaled active waiting time. Pausing the game stops this clock.</summary>
public sealed class CustomerMorale
{
    public const double DeclineStarts = 60, NeutralStarts = 90, DisappointedStarts = 150, LeavesAt = 180;
    public double WaitSeconds { get; private set; }
    internal void Restore(double seconds) => WaitSeconds = seconds;
    public double Value => Math.Clamp(1 - Math.Max(0, WaitSeconds - DeclineStarts) / (LeavesAt - DeclineStarts), 0, 1);
    public CustomerMood Mood => WaitSeconds < NeutralStarts ? CustomerMood.Happy : WaitSeconds < DisappointedStarts ? CustomerMood.Neutral : CustomerMood.Disappointed;
    public bool ReadyToLeave => WaitSeconds >= LeavesAt;
    public void Advance(double realSeconds, bool waiting, bool waitingForStock = false)
    {
        if (waiting && double.IsFinite(realSeconds) && realSeconds > 0)
            WaitSeconds += realSeconds * (waitingForStock ? 1.5 : 1);
    }
    public void Reassure(double seconds = 24) => WaitSeconds = Math.Max(0, WaitSeconds - seconds);
}
