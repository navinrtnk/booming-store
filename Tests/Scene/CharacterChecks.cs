// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class CharacterChecks
{
    internal static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        var roster = CharacterCast.Roster.ToArray();
        check(roster.Length == 59 && roster.Select(look => look.Asset).Append(CharacterCast.Owner.Asset).Distinct().Count() == 60 &&
            CharacterCast.Roster.Select(look => look.Age).Distinct().Count() == 4 &&
            CharacterCast.Roster.Select(look => look.Build).Distinct().Count() == 4, "The cast must have distinct models and include every age and build.");
        check(roster.All(look => look.Hairstyle != CharacterCast.Owner.Hairstyle), "Only the owner should use her loose long hairstyle.");
        check(roster.Where(look => look.Feminine).All(look => look.Hairstyle is not ("bald" or "receding")) &&
            roster.Any(look => look.Hairstyle == "bald") && roster.Any(look => look.Hairstyle == "receding"),
            "The roster should reserve bald and receding styles for selected men.");
        foreach (var look in roster.Prepend(CharacterCast.Owner)) CheckAppearance(look, check);
        var visitors = CharacterCast.VisitorIds.Select(CharacterCast.Get).ToArray();
        check(visitors.Select(look => (look.Hairstyle, look.Hair, look.Outfit, look.Clothes)).Distinct().Count() == visitors.Length,
            "Visitors should have distinct hair and wardrobe combinations.");
        check(visitors.Count(look => look.Outfit == "denim") >= 4 && visitors.Count(look => look.Outfit == "track") >= 4 &&
            visitors.Where(look => look.Feminine && look.Age == CharacterAge.Senior).All(look => look.Outfit is "work" or "layered"),
            "The wardrobe should include denim, activewear and covered outfits for seniors.");
        var cast = new CharacterCast();
        var looks = new HashSet<int>();
        for (var i = 0; i < CharacterCast.VisitorIds.Count; i++)
        {
            var id = cast.ChooseVisitor();
            looks.Add(id); cast.Claim(id);
        }
        check(looks.Count == 50 && !looks.Any(CharacterCast.StaffOnly), "Only shoppers should appear across a full visitor rotation.");
        cast.Release(looks.First());
        check(cast.ChooseVisitor() == looks.First(), "A departing visitor must release their appearance for a later visit.");
        var lightToTan = new[] { new Color("f9e4cf"), new Color("f2d5b9"), new Color("e9c5a9"), new Color("dfb295"), new Color("d9aa8d") };
        check(lightToTan.All(tone => roster.Count(look => look.Skin == tone) >= 2), "Light-skinned characters should use a range of warm skin tones.");
        var athlete = CharacterCast.Get(9);
        check(athlete.Pace > (athlete with { Age = CharacterAge.Senior }).Pace && athlete.Pace > (athlete with { Build = CharacterBuild.Fuller }).Pace,
            "Age and build should both influence pace.");

        game.NewStore();
        var entry = game.Navigation.Entrance;
        var inward = game.Navigation.EntranceDirection;
        var sidewalk = entry - inward * 1.15f;
        var sideways = Vector3.Up.Cross(inward) * 2.0f;
        check(game.Navigation.CanCrossEntrance(sidewalk, entry) &&
            !game.Navigation.CanCrossEntrance(sidewalk + sideways, entry + sideways),
            "Only the doorway should admit shoppers from the sidewalk.");
        game.SetSpeed(StoreGame.FastSpeed);
        var owner = game.Keeper.Actor;
        owner.PlaceAt(new(0, 0, 2.8f));
        var shopper = new Shopper(); game.AddChild(shopper); shopper.Build(game, 70); game.Shoppers.Add(shopper);
        shopper.PlaceAt(new(0, 0, 1.6f));
        check(game.Staff.Hire(EmployeeRole.Restocking) && game.Staff.Summon(0), "The movement check could not summon staff.");
        var employee = game.Staff.Actors.Single();
        var shirt = employee.FindChild("UniformShirt", true, false) as MeshInstance3D;
        var trousers = employee.FindChild("UniformTrousers", true, false) as MeshInstance3D;
        check(shirt?.GetSurfaceOverrideMaterial(0) is StandardMaterial3D shirtMat &&
            trousers?.GetSurfaceOverrideMaterial(0) is StandardMaterial3D trousersMat &&
            shirtMat.AlbedoColor == CharacterCast.Uniform(employee.AppearanceId).Shirt &&
            trousersMat.AlbedoColor == CharacterCast.Uniform(employee.AppearanceId).Trousers,
            "The employee must wear the player's coordinated shirt and trousers.");
        employee.PlaceAt(new(-2, 0, 2.8f));
        check(shopper.WalkingPace < employee.WalkingPace && employee.WalkingPace < owner.WalkingPace, "Walking pace should be shopper, employee, then owner.");
        var identity = employee.AppearanceId;
        var shirtMaterial = shirt?.GetSurfaceOverrideMaterial(0);
        check(game.Staff.ClockOut(0) && game.Staff.Summon(0) && game.Staff.Actors.Single().AppearanceId == identity,
            "The same employee must keep their identity when clocking back in.");
        var returnedShirt = game.Staff.Actors.Single().FindChild("UniformShirt", true, false) as MeshInstance3D;
        check(shirtMaterial != null && returnedShirt?.GetSurfaceOverrideMaterial(0) == shirtMaterial,
            "A returning employee should reuse the cached appearance material.");
        game.Staff.ClockOut(0);
        check(StoreState.Parse(game.State.Serialize()).Employees[0].Appearance == identity, "An employee must retain their appearance across save and load.");

        check(owner.WalkTo(new(0, 0, .48f)), "The owner could not start the test route.");
        var smallestGap = float.MaxValue;
        var yielded = false;
        for (var i = 0; i < 250 && owner.IsWalking; i++)
        {
            await frame();
            smallestGap = Math.Min(smallestGap, owner.Position.DistanceTo(shopper.Position));
            yielded |= Math.Abs(shopper.Position.X) > .23f;
        }
        check(yielded && smallestGap >= .32f && owner.Position.DistanceTo(new(0, 0, .48f)) < .16f,
            $"A shopper must step aside and let the owner pass without overlap. Yielded={yielded}, gap={smallestGap:F2}, owner={owner.Position}.");
        var item = new StoreItem { Id = game.State.NextId++, Kind = "tv43", X = -.55f, Z = game.State.StarterTable!.Z,
            Y = game.State.StarterTable.Product.Surface, ParentId = game.State.StarterTable.Id, Price = 469, ForSale = true };
        game.State.Items.Add(item);
        game.Rebuild();
        game.Shoppers.Remove(shopper);
        game.ToggleOpen();
        game.Shoppers.Add(shopper);
        check(game.Open, $"The patrol fixture must open for trading. {game.Status}");
        for (var i = 0; i < 400 && !shopper.AvailableForSocial; i++) await frame();
        check(shopper.AvailableForSocial, "The test shopper could not reach the sales floor.");
        check(game.Staff.Summon(0), "The restocker could not clock back in to watch the floor.");
        var restocker = game.Staff.Actors.Single();
        bool WatchingShopper() => !restocker.IsWalking && restocker.AttentionTarget is { } focus &&
            game.Shoppers.Any(guest => guest.AvailableForSocial && focus.DistanceTo(guest.EyeFocus) < .55f);
        for (var i = 0; i < 430 && !WatchingShopper(); i++) await frame();
        check(WatchingShopper(), $"The idle restocker should watch a shopper from a standby spot. {game.Staff.DebugStatus}");
        // Use an empty trading floor so a service request cannot preempt the patrol.
        foreach (var guest in game.Shoppers)
        {
            guest.ReleaseAppearance();
            guest.QueueFree();
        }
        game.Shoppers.Clear();
        check(game.Staff.SetRole(0, EmployeeRole.Sales), "The restocker could not switch to sales.");
        restocker.PlaceAt(new(-1.8f, 0, 2.7f));
        var start = restocker.Position;
        for (var i = 0; i < 660 && restocker.Position.DistanceTo(start) < .6f; i++) await frame();
        check(restocker.Position.DistanceTo(start) >= .6f,
            $"An open shop's sales employee should walk the floor or approach a shopper. Open={game.Open}. {game.Staff.DebugStatus}");
        game.NewStore();
        game.SetSpeed(StoreGame.SlowSpeed);
        await frame();
    }

    private static void CheckAppearance(CharacterLook look, Action<bool, string> check)
    {
        var path = $"res://Assets/Customer/Avatars/{look.Asset}.glb";
        var scene = ResourceLoader.Load<PackedScene>(path, cacheMode: ResourceLoader.CacheMode.Ignore);
        check(scene != null, $"{look.Asset} could not be loaded.");
        var instance = scene!.Instantiate<Node3D>();
        try
        {
            var meshes = instance.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToArray();
            var skin = meshes.SingleOrDefault(mesh => mesh.Name == "Skin");
            var skinTexture = (skin?.Mesh.SurfaceGetMaterial(0) as StandardMaterial3D)?.AlbedoTexture;
            check(skin?.Skin != null && skinTexture != null, $"{look.Asset} should have a skinned, textured body.");
            var hair = meshes.Where(mesh => mesh.Name.ToString() is "Hair" or "FlowingHair" or "ScalpHair").ToArray();
            if (look.Hairstyle == "bald")
            {
                check(hair.Length == 0, $"{look.Asset} should have a clean-shaven scalp.");
                return;
            }

            check(hair.Length == 1 && hair[0].Mesh.GetSurfaceCount() == 1 && hair[0].Skin != null,
                $"{look.Asset} should have one skinned hair surface.");
            var surface = (ArrayMesh)hair[0].Mesh;
            var material = surface.SurfaceGetMaterial(0) as StandardMaterial3D;
            var owner = look == CharacterCast.Owner;
            check(material?.AlbedoTexture != null && material.Transparency ==
                (owner || look.Hairstyle == "receding" ? BaseMaterial3D.TransparencyEnum.AlphaScissor : BaseMaterial3D.TransparencyEnum.Disabled),
                $"{look.Asset} should use the intended hair material.");
            if (!owner)
                check(surface.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Color].AsColorArray().Length > 0,
                    $"{look.Asset} is missing the shared strand shading.");
            if (look.Hairstyle is "long01" or "ponytail01" or "braid01")
                check(surface.GetBlendShapeCount() == 3, $"{look.Asset} is missing the hair sway shapes.");
        }
        finally { instance.Free(); }
    }

    internal static async Task PreviewHair(StoreGame game)
    {
        var actor = game.Keeper.Actor;
        var asset = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--hair-actor="))?.Split('=', 2)[1];
        if (asset != null)
        {
            var id = Array.FindIndex(CharacterCast.Roster.ToArray(), look => look.Asset == asset);
            if (id < 0) throw new ArgumentException($"Unknown hair preview character {asset}.");
            actor.Hide();
            foreach (var person in game.FindChildren("*", "", true, false).OfType<PersonActor>().Where(person => person.AppearanceId == id))
            {
                person.Hide();
                person.SetProcess(false);
                person.ReleaseAppearance();
            }
            actor = new PersonActor();
            game.AddChild(actor);
            actor.Build(game, id, appearance: id);
        }
        var folder = ProjectSettings.GlobalizePath($"res://.tools/{(asset ?? "owner")}-hair-approval");
        Directory.CreateDirectory(folder);
        game.Hud.ToggleChrome();
        game.SetSpeed(0);
        actor.PlaceAt(new(0, 0, .7f));
        actor.OrientToward(actor.Position + Vector3.Back);
        game.Camera.Fov = 15;
        foreach (var (angle, yaw, pitch) in new[] {
            ("front", .06f, .22f), ("three-quarter", .72f, .25f), ("profile", 1.45f, .23f), ("other-profile", 1.45f, .23f), ("rear-left", 2.48f, .36f),
            ("back", Mathf.Pi, .32f), ("rear-right", -2.48f, .36f), ("crown", 2.60f, .90f) })
        {
            // Use the clear side of the room for both profiles.
            actor.Rotation = new(0, angle == "other-profile" ? 2.90f : 0, 0);
            game.Camera.ZoomTo(actor.Position + Vector3.Up * (actor.EyeFocus.Y - .60f));
            game.Camera.AdjustAngles(yaw - game.Camera.Yaw, pitch - game.Camera.Pitch, -2);
            for (var i = 0; i < 12; i++) await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
            await game.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var result = game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, angle + ".png"));
            if (result != Error.Ok) throw new IOException($"Could not capture {angle}. {result}");
        }
        GD.Print($"HAIR_PREVIEW {actor.AppearanceAsset} angles=8");
        await game.QuitCleanly();
    }

    internal static async Task Preview(StoreGame game)
    {
        var folder = ProjectSettings.GlobalizePath("res://.tools/cast-review");
        Directory.CreateDirectory(folder);
        async Task Capture(string filename, int frames = 26)
        {
            for (var i = 0; i < frames; i++) await game.ToSignal(game.GetTree(), SceneTree.SignalName.ProcessFrame);
            await game.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var result = game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, filename + ".png"));
            GD.Print($"CAST_FRAME {filename}: {result}");
        }
        game.Hud.ToggleChrome();
        game.Keeper.Actor.PlaceAt(new(.4f, 0, .25f));
        game.Keeper.Actor.OrientToward(new(.75f, 0, 2.75f));
        var ids = new[] { 26, 11, 10, 17, 14 };
        var actors = new PersonActor[ids.Length];
        var positions = new[] { new Vector3(-2, 0, -.34f), new Vector3(-.93f, 0, .30f), new Vector3(1.42f, 0, .1f),
            new Vector3(2.18f, 0, -.56f), new Vector3(-.38f, 0, -.65f) };
        for (var i = 0; i < ids.Length; i++)
        {
            var actor = new PersonActor(); game.AddChild(actor); actor.Build(game, ids[i], appearance: ids[i]);
            actors[i] = actor;
            actor.PlaceAt(positions[i]); actor.OrientToward(new(.8f, 0, 3));
        }
        game.SetSpeed(StoreGame.SlowSpeed);
        game.Camera.Home(); game.Camera.ZoomTo(new(.02f, .44f, .15f)); game.Camera.AdjustAngles(-.48f, -.14f, 1.16f);
        await Capture("cast");
        var owner = game.Keeper.Actor;
        game.Camera.ZoomTo(owner.Position + Vector3.Up * .90f); game.Camera.AdjustAngles(-.03f, -.14f, -2);
        owner.React(PersonBeat.Greeting, game.Camera.GlobalPosition, VoiceLine.Greeting);
        await Capture("owner");
        game.Camera.ZoomTo(owner.Position + Vector3.Up * .52f); game.Camera.AdjustAngles(.04f, -.20f, -2);
        await Capture("hands");
        owner.React(PersonBeat.Chat, game.Camera.GlobalPosition, VoiceLine.Browse);
        await Capture("open-palms", 23);
        game.Camera.Home(); game.Camera.ZoomTo(new(.02f, .54f, .15f)); game.Camera.AdjustAngles(-.48f, -.14f, .48f);
        for (var i = 0; i < actors.Length; i++) actors[i].React(i % 2 == 0 ? PersonBeat.Chat : PersonBeat.Greeting, owner.EyeFocus);
        await Capture("gestures", 18);
        for (var i = 0; i < actors.Length; i++) actors[i].WalkTo(positions[i] + new Vector3(.2f, 0, 2.2f));
        owner.WalkTo(owner.Position + new Vector3(.2f, 0, 2.2f));
        for (var i = 0; i < 5; i++) await Capture($"walk-{i}", 4);
        await game.QuitCleanly();
    }
}
