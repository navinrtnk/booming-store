// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using static BoomingStore.Geometry;

namespace BoomingStore;

/// <summary>Exterior showrooms frame the playable lot. Their sales run on the market clock.</summary>
internal static class NeighborhoodVisuals
{
    public static void Build(Node3D district, StoreGame game)
    {
        var state = game.State;
        var paving = StoreVisuals.Mat("cbcbd1");
        RoundedBox(district, "Foundation", new(state.HalfWidth * 2 + .4f, .3f, state.HalfDepth * 2 + .4f), new(0, -.18f, 0), paving, .06f);
        if (state.Market == null) return;

        Box(district, "Promenade", new(34, .12f, 3.8f), new(0, -.15f, 5.7f), paving);
        NeighborhoodLandscape.Build(district);
        BuildRival(district, game, RivalStore.Electronics, -10, 10);
        BuildRival(district, game, RivalStore.Furniture, 10.6f, 11.2f);
    }

    private static void BuildRival(Node3D district, StoreGame game, RivalStore rival, float x, float width)
    {
        var visuals = game.Visuals;
        var tech = rival == RivalStore.Electronics;
        var building = Group(district, tech ? "ElectronicsRival" : "FurnitureRival", new(x, 0, -.8f));
        var masonry = StoreVisuals.Mat(tech ? "475b71" : "bda48d");
        var fascia = StoreVisuals.Mat(tech ? "202e40" : "514136");
        var trim = StoreVisuals.Mat(tech ? "7a9da9" : "c9aa80", .38f, .35f);
        const float depth = 9.5f, front = depth / 2;
        var obstacles = new List<Rect2>
        {
            ShopNavigation.Footprint(new(0, 0, -front), new(width, .20f)),
            ShopNavigation.Footprint(new(-width / 2, 0, 0), new(.19f, depth)),
            ShopNavigation.Footprint(new(width / 2, 0, 0), new(.19f, depth))
        };
        Box(building, "Footing", new(width + .3f, .23f, depth + .3f), new(0, -.13f, 0), fascia);
        Box(building, "DisplayFloor", new(width, .1f, depth), new(0, -.045f, 0), tech ? visuals.Noir : visuals.Floor);
        Box(building, "RearWall", new(width, 3.7f, .2f), new(0, 1.85f, -front), masonry);
        foreach (var edge in new[] { -width / 2, width / 2 })
            Box(building, "SideWall", new(.19f, 3.7f, depth), new(edge, 1.85f, 0), masonry);
        Box(building, "RearCanopy", new(width + .5f, .23f, 3.3f), new(0, 3.76f, -3.1f), fascia);
        Box(building, "StorefrontHeader", new(width + .32f, 1.05f, .34f), new(0, 3.32f, front), fascia);
        Box(building, "StorefrontTrim", new(width + .4f, .075f, .58f), new(0, 2.77f, front), trim);
        Text(building, "BusinessName", NeighborhoodMarket.Name(rival).ToUpperInvariant(), new(0, 3.41f, front + .18f), .0075f, new("f5e6c9"), 68);
        Text(building, "Department", tech ? "ELECTRONICS" : "FURNITURE", new(0, 3.02f, front + .18f), .0028f, new("e2d2b9"), 50);
        foreach (var sign in new[] { -1, 1 })
        {
            var displayX = sign * (width / 4 + .28f);
            obstacles.Add(ShopNavigation.Footprint(new(sign * (width / 4 + .43f), 0, front), new(width / 2 - .86f, .25f)));
            Box(building, "Glass", new(width / 2 - 1.05f, 2.7f, .025f), new(displayX, 1.4f, front), visuals.Glass);
            foreach (var mullion in new[] { sign * .85f, displayX, sign * (width / 2 - .08f) })
                Box(building, "Mullion", new(.07f, 2.76f, .09f), new(mullion, 1.38f, front + .04f), trim);
            Box(building, "WindowBase", new(width / 2 - .8f, .14f, .25f), new(displayX, .1f, front), fascia);
        }
        var models = tech
            ? new[] { "tv43", "tv55", "tv65", "tv75", "tv32", "console", "laptop_basic", "speaker", "soundbar" }
            : new[] { "sofa", "loveseat", "chair", "lamp", "plant", "vase", "candle", "books" };
        var displays = new List<RivalShowroom.Display>();
        for (var i = 0; i < models.Length; i++)
        {
            var left = i % 2 == 0;
            var column = left ? -1 : 1;
            var row = i / 2;
            var px = column * 3.42f;
            var pz = 3.1f - row * 1.55f;
            var product = Catalog.Get(models[i]);
            var onTable = tech || product.Category == "Objects";
            var rotation = left ? 90 : 270;
            if (onTable)
            {
                Box(building, "DisplayBench", new(.73f, .72f, 1.30f), new(px, .36f, pz), masonry);
                Box(building, "DisplayTop", new(.78f, .063f, 1.44f), new(px, .76f, pz), trim);
            }
            var item = new StoreItem { Kind = product.Id, X = px, Y = onTable ? .80f : 0, Z = pz, Color = 2 + row, Rotation = rotation };
            var footprint = item.Footprint;
            if (onTable) footprint = new(Math.Max(.78f, footprint.X), Math.Max(1.44f, footprint.Y));
            obstacles.Add(ShopNavigation.Footprint(item.Position, footprint));
            var merchandise = visuals.Item(building, item);
            var approach = new Vector3(column * (i <= 1 && !tech ? 2.25f : 2.43f), 0, pz);
            displays.Add(new(product, approach, item.Position + Vector3.Up * .4f, merchandise));
        }
        if (!tech)
        {
            var planter = new StoreItem { Kind = "plant", X = 4.8f, Z = -3.72f, Color = 2 };
            visuals.Item(building, planter);
            obstacles.Add(ShopNavigation.Footprint(planter.Position, planter.Footprint));
        }
        foreach (var z in new[] { -2.5f, .3f, 2.8f })
        {
            building.AddChild(new OmniLight3D
            {
                Position = new(0, 3.45f, z), LightColor = new(tech ? "e0efff" : "ffebcf"),
                LightEnergy = tech ? .72f : .66f, OmniRange = 6.3f, ShadowEnabled = false
            });
        }
        for (var i = 0; i < 3; i++)
        {
            var xInset = width / 2 - .15f;
            Box(building, "AccentInset", new(.08f, .055f, 2.1f), new(-xInset, 2.48f, 2.8f - i * 2.55f), trim);
            Box(building, "AccentInset", new(.08f, .055f, 2.1f), new(xInset, 2.48f, 2.8f - i * 2.55f), trim);
        }
        var register = new StoreItem { Kind = "checkout", X = .35f, Z = -3.27f, Color = tech ? 6 : 4 };
        visuals.Item(building, register, signage: false);
        obstacles.Add(ShopNavigation.Footprint(register.Position, register.Footprint + Vector2.One * .06f));
        var hoursSign = Text(building, "Hours", "OPEN", new(.98f, 1.85f, front + .07f), .0022f, new("e7dabc"), 50);
        var showroom = new RivalShowroom();
        building.AddChild(showroom);
        showroom.Build(game, rival, register, displays, hoursSign, obstacles);
    }
}
