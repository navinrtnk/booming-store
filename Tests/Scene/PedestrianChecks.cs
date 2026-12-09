// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

internal static class PedestrianChecks
{
    internal static async Task Run(StoreGame game, Action<bool, string> check, Func<Task> frame)
    {
        game.NewStore();
        game.SetSpeed(StoreGame.FastSpeed);
        var owner = game.Keeper.Actor;
        var first = Spawn(12);
        var second = Spawn(21);
        var third = Spawn(25);
        Shopper Spawn(int profile)
        {
            var shopper = new Shopper();
            game.AddChild(shopper);
            shopper.Build(game, profile);
            game.Shoppers.Add(shopper);
            return shopper;
        }

        // Run the production movement loop for each shopper, with their shopping logic held in place.
        foreach (var shopper in new[] { first, second, third }) shopper.SetProcess(false);
        async Task<bool> Advance(PersonActor[] actors, Func<bool> arrived)
        {
            var clear = true;
            for (var i = 0; i < 420; i++)
            {
                foreach (var person in actors)
                {
                    if (person == owner) continue;
                    var from = person.Position;
                    person.StepTrafficForTest(1 / 30f);
                    clear &= game.Navigation.CanStep(from, person.Position);
                    foreach (var other in actors)
                        clear &= other == person || person.Position.DistanceTo(other.Position) >=
                            PersonActor.PedestrianSpacing(person, other) - .012f;
                }
                await frame();
                if (arrived()) return clear;
            }
            return false;
        }

        owner.PlaceAt(new(2.3f, 0, 2.9f));
        first.PlaceAt(new(0, 0, 2.8f));
        second.PlaceAt(new(0, 0, 1.62f));
        third.PlaceAt(new(0, 0, .47f));
        var goal = new Vector3(0, 0, .41f);
        check(first.WalkTo(goal), "Could not start the shopper's route.");
        var stepped = false;
        check(await Advance([first, second, third], () =>
        {
            stepped |= Math.Abs(second.Position.X) > .32f;
            return !first.IsWalking && first.Position.DistanceTo(goal) < .05f;
        }) && stepped, $"A shopper should pass idle shoppers and reach an occupied destination. {first.Position}.");

        // Both shoppers must complete their original routes in a narrow aisle with openings at the ends.
        game.State.Items.Add(new StoreItem { Kind = "table", Id = game.State.NextId++, X = -.86f, Z = 1.3f, Rotation = 90 });
        game.State.Items.Add(new StoreItem { Kind = "table", Id = game.State.NextId++, X = .86f, Z = 1.3f, Rotation = 90 });
        game.Navigation.Rebuild(game.State);
        var start = new Vector3(0, 0, 3.15f);
        var end = new Vector3(0, 0, -.08f);
        first.PlaceAt(start); second.PlaceAt(end); third.PlaceAt(new(2.22f, 0, 3.3f));
        check(first.WalkTo(end) && second.WalkTo(start), "The single-file aisle should be walkable.");
        check(await Advance([first, second, third], () => !first.IsWalking && !second.IsWalking &&
            first.Position.DistanceTo(end) < .05f && second.Position.DistanceTo(start) < .05f),
            $"Head-on shoppers failed to make room without crossing furniture. First {first.Position}, second {second.Position}.");

        foreach (var shopper in new[] { first, second, third })
        {
            game.Shoppers.Remove(shopper);
            shopper.ReleaseAppearance();
            shopper.QueueFree();
        }
        game.NewStore();
        await frame();
    }
}
