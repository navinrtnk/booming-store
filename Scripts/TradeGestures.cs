// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class TradeGestures
{
    public const float PickupTime = 2.35f, PlacementTime = 1.75f;
    public static Vector3 LocalPoint(StoreItem item, Vector3 offset) =>
        item.Position + offset.Rotated(Vector3.Up, Mathf.DegToRad(item.Rotation));

    public static Vector3 TabletCenter(string kind) =>
        kind == "table" ? new(-.54f, .98f, -.34f) : new(0, 1.16f, -.28f);
    private static Vector3 TabletTouch(StoreItem register, int button) =>
        LocalPoint(register, TabletCenter(register.Kind) + new Vector3(-.045f + button * .062f, .025f - button * .027f, -.017f));

    public static void Checkout(PersonActor actor, StoreItem register, Vector3? customer, float payment, float dt, Vector3 origin = default)
    {
        actor.Face(LocalPoint(register, Vector3.Back), dt);
        actor.GestureAmount = Mathf.Max(Pulse(payment, .06f, .27f), Pulse(payment, .39f, .59f));
        actor.ReachTarget = origin + TabletTouch(register, payment < .32f ? 0 : 1);
        actor.AttentionTarget = actor.GestureAmount > .10f ? actor.ReachTarget : customer;
    }

    public static Vector3? SupplyApproach(ShopNavigation nav, StoreItem source, Vector3 from)
    {
        if (source.Kind != "stockroom") return nav.Approach(source, from);
        var front = LocalPoint(source, new(-.05f, 0, .87f));
        return nav.CanReach(from, front) ? front : null;
    }

    public static float Pickup(PersonActor actor, StoreItem source, float elapsed, float dt)
    {
        var cabinet = source.Kind == "stockroom";
        var target = cabinet ? LocalPoint(source, new(.045f, .99f, .41f)) : source.Position + Vector3.Up * .93f;
        actor.FaceWorld(target, dt);
        actor.ReachTarget = actor.AttentionTarget = target;
        var progress = elapsed / PickupTime;
        actor.GestureAmount = cabinet ? Mathf.Max(Pulse(progress, .04f, .45f), Pulse(progress, .48f, 1.04f)) : Pulse(progress, .12f, 1.04f);
        return cabinet ? Mathf.SmoothStep(.15f, .40f, progress) : 0;
    }

    public static void Placement(PersonActor actor, StoreItem item, float elapsed, float dt)
    {
        var target = item.Position + Vector3.Up * .15f;
        actor.FaceWorld(target, dt);
        actor.AttentionTarget = target;
        var direction = target - actor.GlobalPosition;
        direction.Y = 0;
        var progress = Mathf.SmoothStep(0, PlacementTime, elapsed);
        var height = Mathf.Lerp(1.02f, Mathf.Clamp(target.Y, .43f, 1.20f), progress);
        actor.CarryTarget = actor.GlobalPosition + direction.LimitLength(Mathf.Lerp(.34f, .46f, progress)) + Vector3.Up * height;
        actor.GestureAmount = 0;
    }

    public static void Clear(PersonActor actor)
    {
        actor.CarryTarget = actor.ReachTarget = actor.AttentionTarget = null;
        actor.GestureAmount = 0;
    }

    private static float Pulse(float time, float start, float end) =>
        time <= start || time >= end ? 0 : Mathf.Sin(Mathf.Pi * (time - start) / (end - start));
}
