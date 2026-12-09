// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using System.Text.Json;

namespace BoomingStore;

internal enum CharacterAge { OlderTeen, YoungAdult, Adult, Senior }
internal enum CharacterBuild { Lean, Average, Fuller, Athletic }

internal sealed record CharacterLook(string Asset, CharacterAge Age, CharacterBuild Build, bool Feminine,
    string Outfit, Color Clothes, string Hairstyle, Color Hair, Color Skin, Color Eyes)
{
    internal float Pace => (Age switch { CharacterAge.Senior => .87f, CharacterAge.Adult => .97f, _ => 1f }) *
        (Build switch { CharacterBuild.Fuller => .92f, CharacterBuild.Athletic => 1.04f, _ => 1f });
}

/// <summary>Stable staff identities and distinct appearances across the three live shops.</summary>
internal sealed class CharacterCast
{
    private sealed record AvatarProfile(string Asset, string Sex, string Age, string Build, string Style,
        string Clothes, string Hair, string HairTint, string SkinTint);

    // Indexes are persisted in employee saves. Append new models at the end of the roster.
    private static readonly CharacterLook[] Looks = LoadRoster();

    internal static readonly CharacterLook Owner = Look("shopkeeper", CharacterAge.YoungAdult, CharacterBuild.Average,
        true, "dress", "b7c7aa", "long01", "c6a48a", skin: "f0c7a7", eyes: "c1cbb2");
    internal const int FirstEmployeeLook = 6;
    internal const int EmployeeLimit = 9;
    private static readonly int[] VisitorOrder = [11, 9, 19, 15, 20, 12, 13, 10, 18, 17, 14, 21, 16, 22, 23,
        .. Enumerable.Range(24, Looks.Length - 24)];
    internal static IReadOnlyList<int> VisitorIds => VisitorOrder;
    internal static IEnumerable<CharacterLook> Roster => Looks;
    private readonly HashSet<int> _active = [];
    private int _nextVisitor;
    internal int VisitorCursor { get => _nextVisitor; set => _nextVisitor = value; }

    internal static bool StaffOnly(int id) => id is >= 0 and < EmployeeLimit;
    internal static bool IsVisitor(int id) => id >= EmployeeLimit && id < Looks.Length;

    internal static (Color Shirt, Color Trousers, Color Badge) Uniform(int id) => id switch
    {
        0 or 1 or 4 => (new("91aebd"), new("2e414c"), new("c5c9c5")),
        2 or 3 or 5 => (new("bcaa94"), new("51433b"), new("c8a070")),
        _ => (new("94b0a9"), new("2c3b45"), new("d0ab74"))
    };

    private static CharacterLook[] LoadRoster()
    {
        var resource = Godot.FileAccess.GetFileAsString("res://Assets/Customer/cast-roster.json");
        var profiles = JsonSerializer.Deserialize<AvatarProfile[]>(resource, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The character roster is missing.");
        if (profiles.Length < 24 || profiles.Select(profile => profile.Asset).Distinct().Count() != profiles.Length)
            throw new InvalidDataException("The character roster must contain distinct assets.");
        return profiles.Select(profile => Look(profile.Asset, profile.Age switch
        {
            "teen" => CharacterAge.OlderTeen,
            "young" => CharacterAge.YoungAdult,
            "adult" => CharacterAge.Adult,
            "senior" => CharacterAge.Senior,
            _ => throw new InvalidDataException($"Unknown age for {profile.Asset}.")
        }, Enum.Parse<CharacterBuild>(profile.Build, ignoreCase: true), profile.Sex == "female",
            profile.Style, profile.Clothes, profile.Hair, profile.HairTint, profile.SkinTint)).ToArray();
    }

    private static CharacterLook Look(string asset, CharacterAge age, CharacterBuild build, bool feminine,
        string outfit, string clothes, string hairstyle, string hair, string skin = "ffffff", string eyes = "e8d6c1") =>
        new(asset, age, build, feminine, outfit, new(clothes), hairstyle, new(hair), new(skin), new(eyes));

    internal static CharacterLook Get(int id) => Looks[id];

    private int NextAvailableSlot()
    {
        for (var i = 0; i < VisitorOrder.Length; i++)
        {
            var index = (_nextVisitor + i) % VisitorOrder.Length;
            if (!_active.Contains(VisitorOrder[index])) return index;
        }
        return -1;
    }

    internal string? NextVisitorAsset()
    {
        var index = NextAvailableSlot();
        return index < 0 ? null : Looks[VisitorOrder[index]].Asset;
    }

    internal int ChooseVisitor()
    {
        var index = NextAvailableSlot();
        if (index < 0) throw new InvalidOperationException("The live visitor capacity exceeds the character roster.");
        _nextVisitor = (index + 1) % VisitorOrder.Length;
        return VisitorOrder[index];
    }

    internal void Claim(int id)
    {
        if (!_active.Add(id)) throw new InvalidOperationException($"Character {Looks[id].Asset} is already active.");
    }
    internal void Release(int id) => _active.Remove(id);
}
