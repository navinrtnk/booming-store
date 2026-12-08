// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;
using static BoomingStore.Geometry;

namespace BoomingStore;

internal static class NeighborhoodLandscape
{
    public static void Build(Node3D district)
    {
        var grounds = Group(district, "Landscaping");
        var grass = Lawn();
        var edging = StoreVisuals.Mat("aca698", .94f);
        var mulch = StoreVisuals.Mat("514239", .96f);
        var bark = StoreVisuals.Mat("59473a", .96f);
        var leaves = new[] { StoreVisuals.Mat("344f2e", .95f), StoreVisuals.Mat("476639", .96f), StoreVisuals.Mat("617445", .93f), StoreVisuals.Mat("818952", .95f) };
        Box(grounds, "ParkLawn", new(58, .105f, 19.5f), new(0, -.16f, -15.15f), grass);
        foreach (var side in new[] { -1, 1 })
        {
            Box(grounds, "ShopMedian", new(1.35f, .10f, 9.65f), new(side * 4.07f, -.16f, -1.02f), grass);
            Box(grounds, "OuterLawn", new(9.5f, .105f, 12.6f), new(side * 22, -.16f, .65f), grass);
            var path = side > 0 ? 16.65f : -16.1f;
            Box(grounds, "SidewalkExtension", new(11.6f, .11f, 1.72f), new(side * 21.7f, -.145f, 6.25f), edging);
            Box(grounds, "RearPath", new(.9f, .08f, 12.1f), new(path, -.08f, -4.0f), edging);
        }
        for (var i = 0; i < 25; i++)
        {
            var x = (i - 12) * 1.4f;
            Box(grounds, "SidewalkJoint", new(.016f, .003f, 3.7f), new(x, -.087f, 5.7f), edging);
        }
        Box(grounds, "FarVerge", new(58, .11f, 10), new(0, -.165f, 18.0f), grass);
        Box(grounds, "StreetCurb", new(59, .13f, .16f), new(0, -.12f, 12.5f), edging);
        Box(grounds, "StreetCurb", new(59, .13f, .16f), new(0, -.12f, 7.52f), edging);

        var rng = new Random(4317);
        foreach (var (x, z, height) in new (float, float, float)[]
        {
            (-19f,2.2f,3.85f), (19.1f,1.0f,4.0f), (-17.9f,-3.7f,3.6f), (17.5f,-5.9f,3.8f),
            (-14.7f,-8.5f,4.8f), (-8.8f,-9.55f,4.1f), (-3.9f,-7.65f,3.9f),
            (3.7f,-8.5f,4.65f), (8.15f,-10.15f,4.0f), (14.05f,-8.8f,4.2f),
            (-19f,-14f,4.6f), (-10f,-16f,4.5f), (-.7f,-11.8f,4.6f), (7.3f,-15.6f,4.8f), (20f,-13.8f,4.3f)
        }) Tree(grounds, new(x, -.09f, z), height, bark, leaves, rng);
        foreach (var (x, z, width) in new (float,float,float)[]
        {
            (-17.2f,.2f,2.1f), (16.9f,-.3f,1.72f), (-12.6f,-6.75f,2.4f),
            (-4.4f,-5.9f,1.55f), (4.4f,-5.63f,1.62f), (11.5f,-6.5f,2.0f),
            (-12.8f,5.8f,1.22f), (12.8f,5.85f,1.55f)
        }) Bed(grounds, new(x, -.08f, z), width, edging, mulch, leaves, rng);
    }

    private static ShaderMaterial Lawn()
    {
        var shader = new Shader { Code = """
            shader_type spatial;
            varying vec3 world_pos;
            void vertex() { world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
            float grain(vec2 v) { return fract(sin(dot(v, vec2(12.9898, 78.233))) * 43758.5453); }
            void fragment() {
                vec2 coarse = world_pos.xz * 3.5;
                vec2 corner = floor(coarse);
                vec2 u = smoothstep(vec2(0.0), vec2(1.0), fract(coarse));
                float variation = mix(mix(grain(corner), grain(corner + vec2(1,0)), u.x),
                    mix(grain(corner + vec2(0,1)), grain(corner + vec2(1,1)), u.x), u.y);
                float speckle = grain(floor(world_pos.xz * 37.0));
                ALBEDO = mix(vec3(.075,.126,.048), vec3(.171,.234,.092), variation) * mix(.88, 1.10, speckle);
                ROUGHNESS = .98;
            }
            """ };
        return new ShaderMaterial { Shader = shader };
    }

    private static void Tree(Node3D grounds, Vector3 point, float height, Material bark, Material[] leaves, Random rng)
    {
        var tree = Group(grounds, "StreetTree", point);
        var split = new Vector3(.13f, height * .46f, -.02f);
        var crown = new Vector3(.27f, height * .74f, .10f);
        Rod(tree, "Trunk", Vector3.Zero, split, height * .033f, bark);
        Rod(tree, "UpperTrunk", split, crown, height * .018f, bark);
        for (var i = 0; i < 5; i++)
        {
            var angle = i * 2.4f + (float)rng.NextDouble() * .5f;
            var radius = height * (.15f + (float)rng.NextDouble() * .10f);
            var branch = new Vector3(Mathf.Cos(angle) * radius, height * (.66f + i % 3 * .074f), Mathf.Sin(angle) * radius);
            Rod(tree, "Branch", split.Lerp(crown, .35f), branch, height * .011f, bark);
            var spread = height * (.35f + (float)rng.NextDouble() * .08f);
            Foliage(tree, branch, spread, leaves[(i + 1) % leaves.Length], rng);
            Foliage(tree, branch + new Vector3(.13f, height * .13f, .11f), spread * .79f, leaves[(i + 2) % leaves.Length], rng);
        }
        Foliage(tree, crown + Vector3.Up * height * .19f, height * .36f, leaves[2], rng);
    }

    private static readonly SphereMesh Canopy = new() { Radius = .5f, Height = 1, RadialSegments = 13, Rings = 7 };
    private static void Foliage(Node3D parent, Vector3 position, float width, Material material, Random rng)
    {
        var tuft = Mesh(parent, "Foliage", Canopy, position, material);
        tuft.Scale = new(width, width * (.65f + (float)rng.NextDouble() * .27f), width * .89f);
        tuft.RotationDegrees = new((float)rng.NextDouble() * 18, (float)rng.NextDouble() * 360, (float)rng.NextDouble() * 17);
    }

    private static void Bed(Node3D grounds, Vector3 center, float length, Material edge, Material mulch, Material[] leaves, Random rng)
    {
        var bed = Group(grounds, "PlantedBed", center);
        RoundedBox(bed, "StoneEdging", new(length, .14f, .80f), Vector3.Zero, edge, .05f);
        RoundedBox(bed, "Mulch", new(length - .13f, .022f, .66f), new(0, .075f, 0), mulch, .006f);
        var shrubs = Math.Max(3, (int)(length * 3.2f));
        for (var i = 0; i < shrubs; i++)
        {
            var x = Mathf.Lerp(-length * .36f, length * .36f, i / (shrubs - 1f));
            var green = leaves[i % leaves.Length];
            Foliage(bed, new(x, .25f, Mathf.Sin(i * 2.35f) * .14f), .43f, green, rng);
            Foliage(bed, new(x + .10f, .39f, -.14f), .36f, leaves[(i + 1) % leaves.Length], rng);
        }
    }
}
