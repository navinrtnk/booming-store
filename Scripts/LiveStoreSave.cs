// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

// Save coordinates as numbers without serializing Godot's computed vector properties.
internal readonly record struct SavePoint(float X, float Y, float Z)
{
    internal static SavePoint Of(Vector3 point) => new(point.X, point.Y, point.Z);
    internal static SavePoint? Of(Vector3? point) => point is { } value ? Of(value) : null;
    internal Vector3 Value => new(X, Y, Z);
    internal bool IsValid => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z) &&
        Math.Abs(X) <= 50 && Math.Abs(Y) <= 15 && Math.Abs(Z) <= 50;
}

internal sealed record LiveStoreSave(float Speed, float ResumeSpeed, bool Closing, int Profile, ulong NextShopperId,
    int CastCursor, ulong RandomState, float ArrivalTime, float ShopperChat, CameraSave Camera, bool Compact, bool CutWalls,
    int SelectedItem, ulong SelectedShopper, ShopperSave[] Shoppers, ulong[] Queue, OwnerSave Owner, EmployeeSave[] Staff,
    StaffDelaySave[] StaffDelays, RivalSave[] Rivals, CabinetSave[] Cabinets, EditHistorySave? History, BuildSave? Build);

internal sealed record CameraSave(SavePoint Focus, float Yaw, float Pitch, float Distance, bool Following);
internal sealed record EditHistorySave(string[] Undo, string[] Redo);
internal sealed record BuildSave(string Tool, string Category, int Color, int Floor, int Shelf, string? Placing,
    int Moving, int Rotation, SavePoint? WallStart);
internal sealed record CabinetSave(int ItemId, float Target, float Angle);
internal sealed record StaffDelaySave(int ItemId, double Until);
internal sealed record ExpressionSave(PersonBeat Beat, SavePoint? Focus, float Age, float Duration);
internal sealed record VoiceSave(VoiceLine? Next, float Delay, float Cooldown, string? Clip, float Playback, float Mouth);
internal sealed record ActorSave(int Appearance, int Profile, SavePoint Position, float Yaw, SavePoint RoutePosition,
    SavePoint LaneOffset, SavePoint? Destination, SavePoint[] Path, bool Scripted, bool RouteFailed, float Remaining,
    float MoveSpeed, float BlockedFor, float Clock, float Travel, float Walk, float LastStep, float StepCooldown,
    bool Bought, SavePoint? Attention, SavePoint? Reach, SavePoint? CarryTarget, float Gesture, float CarryBlend,
    SavePoint CargoPosition, SavePoint HeadPose, float HairSway, float SmilingEyes, ExpressionSave Expression,
    VoiceSave? Voice, string Thought, int? YieldTo, SavePoint? YieldSpot);

internal sealed record CartLineSave(int ItemId, decimal Price, decimal Cost, bool Used);
internal sealed record CartSave(CartLineSave[] Lines, bool Discounted);
internal sealed record ShopperSave(ulong Id, ActorSave Actor, Shopper.Activity Activity, Shopper.Concern Concern,
    Shopper.Concern LastDeclined, int Register, int Choice, double Wait, float Timer, float PaymentDuration,
    float BrowseDuration, float DecisionRoll, int BrowseGoal, int BasketGoal, float QueueRoute, float StockCheck,
    float ConversationGrace, float ViewRetry, int Conversations, int PitchLevel, string[] Viewed, string[] Declined,
    string? Wanted, string? Pitched, string? Offered, bool OwnerChat, bool OwnerOffer, bool InConversation,
    bool StaffResponding, float SocialCooldown, int[] Picked, CartSave Cart, bool Finished);

internal sealed record OwnerSave(ActorSave Actor, int Stage, float Timer, float KeyRepeat, float RetryCheckout,
    bool ManualWalk, bool CheckoutRequested, ulong Customer, bool OfferDiscount, float ConversationWait, string Status);
internal sealed record EmployeeSave(int Appearance, ActorSave Actor, int Stage, float Timer, float Retry, ulong Customer,
    int ClearingDisplay, SavePoint? Standby, ulong[] Greeted, float PatrolDelay, float WatchDelay, int PatrolStop, ulong Watching);
internal sealed record RivalSave(RivalStore Store, ulong RandomState, int Tickets, float ArriveIn, float AssociateIn,
    float ChatIn, ActorSave Cashier, ActorSave Associate, int Helping, RivalVisitSave[] Visits, int[] Queue);
internal sealed record RivalVisitSave(ActorSave Actor, int Stage, string? Display, float Timer, int Browsed, RivalLineSave[] Basket);
internal sealed record RivalLineSave(string Product, decimal Price);
