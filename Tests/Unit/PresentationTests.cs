// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Security.Cryptography;
using System.Text.Json;
using Godot;
using Xunit;

namespace BoomingStore.Tests;

public class PresentationTests
{
    [Fact]
    public void PreferencesRoundTripSeparatelyFromStoreData()
    {
        var path = Path.Combine(Path.GetTempPath(), "booming-preferences-" + Guid.NewGuid() + ".json");
        try
        {
            var settings = new GamePreferences { Fullscreen = true, Muted = true, Music = .2f, Voices = .55f };
            settings.Save(path); var loaded = GamePreferences.Load(path);
            Assert.True(loaded.Fullscreen && loaded.Muted); Assert.Equal(.55f, loaded.Voices); Assert.Equal(.2f, loaded.Music);
            File.WriteAllText(path, "broken"); Assert.False(GamePreferences.Load(path).Fullscreen);
            Assert.DoesNotContain("Fullscreen", new StoreState().Serialize());
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }

    [Theory]
    [InlineData("{\"Music\":-1}")] [InlineData("{\"Voices\":1.1}")] [InlineData("null")]
    [InlineData("{\"Master\":1e100}")]
    public void InvalidVolumesCannotEnterPresentationSettings(string json) =>
        Assert.Throws<InvalidDataException>(() => GamePreferences.Parse(json));

    [Fact]
    public void LegacyAutomaticCheckoutCannotBeRestoredFromAnOldSave()
    {
        var oldSave = Fixtures.Shop(Fixtures.Item()).Serialize().Insert(1, "\"AutoCheckout\":true,");
        Assert.DoesNotContain("AutoCheckout", StoreState.Parse(oldSave).Serialize());
    }

    [Fact]
    public void MouthEnvelopeIsBoundedAndClosesOutsideTheSpokenClip()
    {
        var envelope = new VoiceEnvelope { Seconds = 2, Mouth = [0, 1, .3f, 0] };
        Assert.Equal(0, envelope.At(-1)); Assert.Equal(0, envelope.At(2));
        Assert.InRange(envelope.At(.5f), .7f, .8f);
        for (var sample = 0; sample < 200; sample++) Assert.InRange(envelope.At(sample / 100f), 0, 1);
    }

    [Theory]
    [InlineData(PersonBeat.Greeting)] [InlineData(PersonBeat.Admire)] [InlineData(PersonBeat.Chat)]
    [InlineData(PersonBeat.Thanks)] [InlineData(PersonBeat.Work)]
    [InlineData(PersonBeat.Hello)] [InlineData(PersonBeat.Listen)] [InlineData(PersonBeat.Concern)]
    public void SocialGesturesEaseInAndSettle(PersonBeat beat)
    {
        var expression = new PersonExpression(); expression.Start(beat, null);
        Assert.Equal(0, expression.Sample(PersonTemperament.Warm).Weight);
        var greatest = 0f;
        for (var frame = 0; frame < 240; frame++)
        {
            expression.Advance(1 / 60f); var pose = expression.Sample(PersonTemperament.Exuberant); greatest = Math.Max(greatest, pose.Weight);
            Assert.InRange(pose.Body.Length(), 0, .06f); Assert.InRange(pose.Head.Length(), 0, .17f);
            Assert.InRange(pose.Torso.Length(), 0, .20f); Assert.InRange(pose.Smile, 0, .68f);
            Assert.InRange(pose.Wave, 0, 1); Assert.InRange(pose.Lead, 0, 1); Assert.InRange(pose.Support, 0, 1);
            Assert.InRange(pose.Brow, 0, .40f); Assert.InRange(pose.Concern, 0, .64f);
        }
        Assert.Equal(1, greatest); Assert.Equal(0, expression.Sample(PersonTemperament.Warm).Weight);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void TalkingSmileClosesTheEyesBriefly(bool owner)
    {
        var expression = new PersonExpression();
        expression.Start(PersonBeat.Greeting, null);
        Assert.Equal(0, expression.SmilingEyes(.65f, .55f, owner));
        expression.Advance(.48f);
        Assert.InRange(expression.SmilingEyes(.65f, .55f, owner), .95f, 1f);
        Assert.Equal(0, expression.SmilingEyes(.65f, 0, owner));
        expression.Advance(1.1f);
        Assert.Equal(0, expression.SmilingEyes(.65f, .55f, owner));
        expression.Start(PersonBeat.Concern, null);
        expression.Advance(.48f);
        Assert.Equal(0, expression.SmilingEyes(.65f, .55f, owner));
        Assert.True(expression.Sample(PersonTemperament.Warm).Concern > 0);
    }

    [Fact]
    public void ShopperTemperamentChangesGestureAndCuriosity()
    {
        var expression = new PersonExpression();
        expression.Start(PersonBeat.Greeting, null);
        expression.Advance(.57f);
        var quiet = expression.Sample(PersonTemperament.Reserved);
        var lively = expression.Sample(PersonTemperament.Exuberant);
        Assert.True(lively.Wave > quiet.Wave * 3 && lively.Smile > quiet.Smile * 3);
        expression.Start(PersonBeat.Admire, null);
        expression.Advance(.57f);
        Assert.True(expression.Sample(PersonTemperament.Curious).Torso.X > expression.Sample(PersonTemperament.Exuberant).Torso.X);
    }

    [Fact]
    public void OpenHandPointsFingersAndPalmAlongTheIntendedAxes()
    {
        var waving = PersonPose.OpenHand(Vector3.Up, Vector3.Back);
        Assert.True((waving * new Vector3(0, -1, .08f).Normalized()).Dot(Vector3.Up) > .999f);
        Assert.True((waving * PersonPose.RestPalm).Dot(Vector3.Back) > .99f);
        var presenting = PersonPose.OpenHand(Vector3.Back, Vector3.Up);
        Assert.True((presenting * PersonPose.RestPalm).Dot(Vector3.Up) > .99f);
    }

    [Theory]
    [InlineData(-1f)] [InlineData(1f)]
    public void HandsClearTheHipsAndCanStillReachInFront(float side)
    {
        var wrist = new Vector3(.12f * side, .93f, .045f);
        var safe = PersonPose.KeepHandClear(wrist, side, .24f, 1);
        Assert.True(safe.X * side >= .264f);
        var reach = new Vector3(.09f * side, 1.06f, .37f);
        Assert.Equal(reach, PersonPose.KeepHandClear(reach, side, .24f, 1));
    }

    [Fact]
    public void RuntimeAudioMatchesItsManifestAndHasNoClippedSamples()
    {
        var root = FindRoot();
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Assets/Audio/sources.json")));
        var clips = manifest.RootElement.GetProperty("outputs").EnumerateArray().ToArray(); Assert.True(clips.Length >= 28);
        foreach (var clip in clips)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, "Assets/Audio", clip.GetProperty("file").GetString()!));
            Assert.Equal(clip.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
            using var reader = new BinaryReader(new MemoryStream(bytes));
            Assert.Equal("RIFF", new string(reader.ReadChars(4))); reader.ReadInt32(); Assert.Equal("WAVE", new string(reader.ReadChars(4)));
            var channels = 0; var dataBytes = 0; var squareSum = 0d; var count = 0;
            while (reader.BaseStream.Position + 8 <= bytes.Length)
            {
                var name = new string(reader.ReadChars(4)); var size = reader.ReadInt32(); var end = reader.BaseStream.Position + size;
                if (name == "fmt ")
                {
                    Assert.Equal(1, reader.ReadInt16()); channels = reader.ReadInt16(); Assert.InRange(channels, 1, 2);
                    Assert.Equal(24000, reader.ReadInt32()); reader.ReadInt32(); reader.ReadInt16(); Assert.Equal(16, reader.ReadInt16());
                }
                if (name == "data")
                {
                    dataBytes = size;
                    for (var i = 0; i < size / 2; i++)
                    {
                        var sample = reader.ReadInt16() / 32768d;
                        Assert.InRange(sample, -.79, .79); squareSum += sample * sample; count++;
                    }
                }
                reader.BaseStream.Position = end + (size % 2);
            }
            Assert.True(dataBytes > 100 && channels > 0); Assert.InRange(Math.Sqrt(squareSum / count), .003, .4);
            Assert.InRange(Math.Abs(dataBytes / (24000d * channels * 2) - clip.GetProperty("seconds").GetDouble()), 0, .0001);
        }
        var envelopes = JsonSerializer.Deserialize<Dictionary<string, VoiceEnvelope>>(
            File.ReadAllText(Path.Combine(root, "Assets/Audio/voices.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(20, envelopes.Count);
        Assert.All(envelopes.Values, e => { Assert.InRange(e.Seconds, .4f, 4); Assert.Contains(e.Mouth, value => value > .5f); Assert.All(e.Mouth, value => Assert.InRange(value, 0, 1)); });
    }
    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "project.godot"))) directory = directory.Parent ?? throw new DirectoryNotFoundException();
        return directory.FullName;
    }
}
