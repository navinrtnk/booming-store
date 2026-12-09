// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class ArmMotionChecks
{
    private static readonly PersonBeat[] SocialBeats = Enum.GetValues<PersonBeat>();

    internal static async Task Run(StoreGame game, Action<bool, string> check)
    {
        game.NewStore();
        game.SetSpeed(StoreGame.MediumSpeed);
        var owner = game.Keeper.Actor;
        var guests = new[] { owner, BuildGuest(game, 26), BuildGuest(game, 35), BuildGuest(game, 51) };
        var rigs = guests.Select(actor => actor.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single()).ToArray();
        var register = game.State.StarterTable!;
        var supply = new StoreItem { Kind = "stockroom", X = 1.9f, Z = -.8f };
        async Task Frame() => await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
        string? failure = null;
        var frames = 0;
        void Inspect(PersonActor actor, Skeleton3D rig, string action, bool standingArms = false)
        {
            foreach (var side in new[] { "L", "R" })
            {
                Transform3D Bone(string part) => rig.GetBoneGlobalPose(rig.FindBone(part + "_" + side));
                var shoulder = Bone("upperarm01");
                var elbow = Bone("lowerarm01");
                var wrist = Bone("wrist");
                var upperSegment = elbow.Origin - shoulder.Origin;
                var lowerSegment = wrist.Origin - elbow.Origin;
                var swing = upperSegment.Normalized();
                var forearm = lowerSegment.Normalized();
                var forward = (rig.GetBoneGlobalPose(rig.FindBone("spine04")).Basis * Vector3.Back).Normalized();
                var flexion = swing.AngleTo(forearm);
                var bend = forearm.Slide(swing).Dot(forward);
                var fingers = wrist.Basis * new Vector3(0, -1, .08f).Normalized();
                if (!float.IsFinite(flexion) || flexion < .012f || flexion > 2.51f || bend < -.025f ||
                    fingers.AngleTo(forearm) > .51f || standingArms && (flexion > .49f || wrist.Origin.Y >= elbow.Origin.Y))
                    failure ??= $"{actor.AppearanceAsset} {side} during {action}: flexion {flexion:F3}, forward bend {bend:F3}, wrist angle {fingers.AngleTo(forearm):F3}";
            }
            frames++;
        }

        for (var i = 0; i < guests.Length; i++)
        {
            var actor = guests[i];
            actor.PlaceAt(new(-2.2f + i * 1.45f, 0, .1f));
            actor.OrientToward(actor.Position + Vector3.Back);
        }
        owner.ResetSocial();
        TradeGestures.Clear(owner);
        owner.SetCargo(null);
        for (var i = 0; i < 75; i++) await Frame();
        for (var sample = 0; sample < 150; sample++)
        {
            if (sample == 18)
                foreach (var actor in guests) actor.WalkTo(actor.Position + Vector3.Back * 2.6f);
            if (sample == 82)
                foreach (var actor in guests) actor.WalkTo(actor.Position + Vector3.Forward * 1.35f + Vector3.Right * .2f);
            if (sample == 120) guests[2].MarkPurchased();
            await Frame();
            var action = sample < 18 ? "idle" : sample < 82 ? "walking" : sample < 120 ? "turn or stop" : "shopping bag";
            for (var i = 0; i < guests.Length; i++) Inspect(guests[i], rigs[i], action, true);
        }
        foreach (var actor in guests) actor.Stop();
        guests[2].ResetPurchase();
        foreach (var beat in SocialBeats)
        {
            foreach (var actor in guests) actor.React(beat, actor.GlobalPosition + new Vector3(.10f, 1.4f, 1.2f));
            for (var sample = 0; sample < 172; sample++)
            {
                await Frame();
                for (var i = 0; i < guests.Length; i++) Inspect(guests[i], rigs[i], beat.ToString());
            }
        }
        owner.ResetSocial();
        owner.PlaceAt(CheckoutCoordinator.StaffSpot(register));
        owner.OrientToward(register.Position);
        for (var sample = 0; sample <= 60; sample++)
        {
            TradeGestures.Checkout(owner, register, null, sample / 60f, 1 / 60f);
            await Frame();
            Inspect(owner, rigs[0], "checkout");
        }
        owner.PlaceAt(new(supply.X, 0, supply.Z + .87f));
        owner.OrientToward(supply.Position);
        for (var sample = 0; sample <= 48; sample++)
        {
            TradeGestures.Pickup(owner, supply, TradeGestures.PickupTime * sample / 48, 1 / 60f);
            await Frame();
            Inspect(owner, rigs[0], "stock pickup");
        }
        TradeGestures.Clear(owner);
        owner.SetCargo("Review box");
        owner.WalkTo(new(1.9f, 0, 1.6f));
        for (var sample = 0; sample <= 125; sample++)
        {
            await Frame();
            Inspect(owner, rigs[0], "carrying stock");
        }
        for (var sample = 0; sample <= 75; sample++)
        {
            TradeGestures.Placement(owner, new StoreItem { X = 1.9f, Z = 2.5f }, TradeGestures.PlacementTime * sample / 75, 1 / 60f);
            await Frame();
            Inspect(owner, rigs[0], "placing stock");
        }
        check(failure == null, $"Arm motion failed on a live rig. {failure}");
        GD.Print($"ARM_MOTION frames={frames} actors={guests.Length} social_beats={SocialBeats.Length}");
        foreach (var actor in guests.Skip(1))
        {
            actor.ReleaseAppearance();
            actor.QueueFree();
        }
        game.NewStore();
        await Frame();
    }

    private static PersonActor BuildGuest(StoreGame game, int appearance)
    {
        var actor = new PersonActor();
        game.AddChild(actor);
        actor.Build(game, appearance, appearance: appearance);
        return actor;
    }

    internal static async Task Preview(StoreGame game)
    {
        var folder = ProjectSettings.GlobalizePath("res://.tools/arm-review");
        Directory.CreateDirectory(folder);
        var actor = game.Keeper.Actor;
        game.Hud.ToggleChrome();
        game.SetSpeed(StoreGame.MediumSpeed);
        actor.PlaceAt(new(0, 0, 1));
        actor.OrientToward(actor.Position + Vector3.Back);
        const float side = 1.22f;
        async Task Capture(string action, int samples, float heading, Action<int>? advance = null, bool follow = false)
        {
            game.Camera.ZoomTo(actor.Position + Vector3.Up * .52f);
            game.Camera.AdjustAngles(heading - game.Camera.Yaw, -.2f, -1.8f);
            for (var i = 0; i < samples; i++)
            {
                advance?.Invoke(i);
                await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
                if (follow) game.Camera.Focus = actor.Position + Vector3.Up * 1.17f;
                if (i % 4 != 2) continue;
                await game.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, $"{action}-{i / 4:00}.png"));
            }
            GD.Print($"ARM_PREVIEW {action} frames={samples / 4}");
        }
        await Capture("idle-side", 12, side);
        actor.WalkTo(new(0, 0, 3.35f));
        await Capture("walk-side", 36, side, follow: true);
        actor.WalkTo(new(-.5f, 0, .9f));
        await Capture("turn-front", 32, -.28f, follow: true);
        actor.PlaceAt(new(0, 0, 1));
        actor.OrientToward(actor.Position + Vector3.Back);
        actor.React(PersonBeat.Greeting, actor.GlobalPosition + new Vector3(0, 1.5f, 1.3f));
        await Capture("wave", 36, -.72f);
        actor.React(PersonBeat.Chat, actor.GlobalPosition + new Vector3(0, 1.45f, 1.3f));
        await Capture("chat", 32, -.86f);

        var register = game.State.StarterTable!;
        actor.ResetSocial();
        actor.PlaceAt(CheckoutCoordinator.StaffSpot(register));
        actor.OrientToward(register.Position);
        await Capture("checkout", 36, -.99f, i => TradeGestures.Checkout(actor, register, null, i / 36f, 1 / 30f));
        var supply = new StoreItem { Kind = "stockroom", X = 1.6f, Z = .3f };
        actor.PlaceAt(new(supply.X, 0, supply.Z + .87f));
        actor.OrientToward(supply.Position);
        await Capture("pickup", 36, -1.15f, i => TradeGestures.Pickup(actor, supply, TradeGestures.PickupTime * i / 36, 1 / 30f));
        TradeGestures.Clear(actor);
        actor.SetCargo("Review box");
        actor.WalkTo(new(1.6f, 0, 2.9f));
        await Capture("carry", 32, -.85f, follow: true);
        actor.Stop();
        var item = new StoreItem { X = actor.Position.X, Z = actor.Position.Z + .83f };
        await Capture("place", 32, -.95f, i => TradeGestures.Placement(actor, item, TradeGestures.PlacementTime * i / 32, 1 / 30f));
        await game.QuitCleanly();
    }
}
