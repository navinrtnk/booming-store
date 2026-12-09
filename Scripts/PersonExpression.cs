// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

public enum PersonBeat { Greeting, Admire, Chat, Thanks, Work, Hello, Listen, Concern }
public enum PersonTemperament { Warm, Reserved, Curious, Exuberant }

/// <summary>Small, smoothly blended social gestures, separate from travel and task state.</summary>
public sealed class PersonExpression
{
    public readonly record struct Pose(Vector3 Body, Vector3 Torso, Vector3 Head, float Smile, float Wave,
        float Lead, float Support, float Weight, float Brow, float Concern)
    {
        public Pose Blend(Pose next, float weight) => new(Body.Lerp(next.Body, weight), Torso.Lerp(next.Torso, weight),
            Head.Lerp(next.Head, weight), Mathf.Lerp(Smile, next.Smile, weight), Mathf.Lerp(Wave, next.Wave, weight),
            Mathf.Lerp(Lead, next.Lead, weight), Mathf.Lerp(Support, next.Support, weight), Mathf.Lerp(Weight, next.Weight, weight),
            Mathf.Lerp(Brow, next.Brow, weight), Mathf.Lerp(Concern, next.Concern, weight));
    }
    public PersonBeat Beat { get; private set; }
    public Vector3? LookAt { get; private set; }
    public float Age { get; private set; } = 10;
    public float Duration { get; private set; } = 1;
    public bool Active => Age < Duration;
    public void Start(PersonBeat beat, Vector3? target, float duration = 2.6f)
    { Beat = beat; LookAt = target; Duration = Math.Max(.2f, duration); Age = 0; }
    public void Advance(float delta) => Age = Mathf.Min(Duration + 1, Age + Math.Max(0, delta));
    internal ExpressionSave Capture() => new(Beat, SavePoint.Of(LookAt), Age, Duration);
    internal void Restore(ExpressionSave saved)
    {
        Start(saved.Beat, saved.Focus?.Value, saved.Duration);
        Age = saved.Age;
    }
    private static float Ease(float value) { var t = Mathf.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
    public Pose Sample(PersonTemperament temperament)
    {
        var fade = Ease(Age / .32f) * Ease((Duration - Age) / .56f);
        var show = temperament switch
        {
            PersonTemperament.Reserved => .30f,
            PersonTemperament.Curious => .76f,
            PersonTemperament.Exuberant => 1.25f,
            _ => .95f
        };
        var accents = .72f + .28f * Mathf.Sin(5.1f * Age);
        var wave = Beat switch { PersonBeat.Greeting => .76f, PersonBeat.Hello => .36f, _ => 0 };
        var (lead, support) = Beat switch
        {
            PersonBeat.Chat => (.78f, .44f), PersonBeat.Thanks => (.42f, .23f), PersonBeat.Admire => (.39f, .12f),
            PersonBeat.Concern => (.19f, .36f), PersonBeat.Greeting => (.12f, .19f), _ => (0, 0)
        };
        var listening = Beat == PersonBeat.Listen;
        var inspect = Beat == PersonBeat.Admire ? (temperament == PersonTemperament.Curious ? 1f : .44f) : 0;
        var positive = Beat is PersonBeat.Greeting or PersonBeat.Hello or PersonBeat.Thanks;
        var smile = Beat switch
        {
            PersonBeat.Greeting or PersonBeat.Thanks => .53f,
            PersonBeat.Hello or PersonBeat.Chat => .41f,
            PersonBeat.Listen => .28f,
            PersonBeat.Admire => .26f,
            _ => 0
        };
        var nod = Mathf.Sin(Age * 4.7f) * (listening ? .079f : .035f);
        var weight = fade * show;
        var sway = Mathf.Sin(Age * 2.35f);
        return new(new Vector3(sway * .023f, positive ? .017f * accents : 0, inspect * .036f) * weight,
            new Vector3(-.035f + inspect * .15f, sway * .11f, -sway * .055f) * weight,
            new Vector3(nod * (.55f + show * .45f) + inspect * .09f, .035f * sway, .067f * show) * fade,
            smile * weight, wave * weight, lead * weight * accents, support * weight * (1.43f - accents), fade,
            (listening ? .32f : .19f + inspect * .23f) * weight, Beat == PersonBeat.Concern ? fade * .61f : 0);
    }

    /// <summary>Closed crescent eyes at the peak of a spoken smile, eased open for the next beat.</summary>
    public float SmilingEyes(float smile, float speech, bool shopkeeper)
    {
        if (Beat is not (PersonBeat.Greeting or PersonBeat.Hello or PersonBeat.Chat or PersonBeat.Thanks)) return 0;
        var smileWeight = Ease((smile - (shopkeeper ? .27f : .17f)) / .16f);
        var phrase = Ease((Age - .13f) / .25f) * Ease((Math.Min(Duration, 1.45f) - Age) / .43f);
        return smileWeight * phrase * Ease(speech * 3.8f);
    }
}
