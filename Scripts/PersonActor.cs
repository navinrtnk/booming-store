// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>Shared skinned person, relaxed posture and distance-driven movement for shoppers and the owner.</summary>
public partial class PersonActor : Node3D
{
    protected StoreGame _game = null!;
    public bool Finished { get; protected set; }
    public bool IsShopkeeper { get; private set; }
    internal int AppearanceId { get; private set; } = -1;
    private int _profile;
    internal string AppearanceAsset { get; private set; } = "";
    internal Vector3 EyeFocus => GlobalPosition + Vector3.Up * (1.54f * _strideScale);
    private bool _appearanceClaimed;
    public bool IsWalking => _path.Count > 0;
    public bool RouteFailed { get; private set; }
    public Vector3? Destination => _destination;
    public Vector3? AttentionTarget { get; set; }
    public Vector3? ReachTarget { get; set; }
    public float GestureAmount { get; set; }
    public Vector3? CarryTarget { get; set; }
    private bool _ambient, _scriptedCourse;
    private RivalShowroom? _showroom;
    private float _poseSeconds, _motionSeconds, _frameSeconds;
    private Vector3 _lowerSpineRest, _upperSpineRest;
    public bool CarryingStock { get; private set; }
    public bool HasBasket { get; set; }
    protected bool _bought;
    private Skeleton3D _rig = null!;
    private Node3D _visual = null!, _bag = null!, _cargo = null!;
    private MeshInstance3D? _flowingHair;
    private readonly PersonExpression _expression = new();
    private PersonExpression.Pose _social;
    private PersonVoice? _voice;
    private float _stepCooldown, _lastStepTravel;
    public bool IsSpeaking => _voice?.IsSpeaking == true;
    public float MouthAmount => _voice?.MouthAmount ?? 0;
    public int ExpressionsStarted { get; private set; }
    private float _previousYaw, _hairSway;
    private FloatingLabel _thought = null!;
    private Label3D _cargoText = null!;
    private readonly Queue<Vector3> _path = new();
    private readonly Dictionary<string, int> _bones = [];
    private enum FaceChannel { BlinkL, BlinkR, Smile, Talk, BrowLift, Concern }
    private readonly record struct FaceRotation(FaceChannel Channel, Quaternion Rotation);
    private readonly record struct FaceBinding(int Bone, FaceRotation[] Rotations);
    private FaceBinding[] _expressions = [];
    private float _cadenceScale, _hipClearance;
    private float _smilingEyes;
    private float _clock, _walk, _travel, _moveSpeed, _remainingDistance, _groundOffset, _walkSpeed, _strideScale, _carryBlend;
    private int _personality, _routeRevision;
    private Vector3 _routePosition, _laneOffset, _headPose;
    private Vector3? _destination;
    private PersonActor? _yieldTo;
    private Vector3? _yieldSpot;
    private float _blockedFor, _detourRetry;
    internal bool IsYielding => _yieldSpot != null;
    internal bool Stalled => _blockedFor > 1.8f;
    private Leg _leftLeg = null!, _rightLeg = null!;
    private ArmRig _leftArm = null!, _rightArm = null!;
    private sealed record Leg(int HipBone, int KneeBone, int FootBone, Vector3 Hip, Vector3 Knee, Vector3 Foot);
    private sealed record ArmRig(int Upper, int Lower, int Wrist, Vector3 Shoulder, Vector3 Elbow, Vector3 Hand,
        FingerJoint[] Fingers)
    {
        internal float LastCurl { get; set; } = -1;
    }
    private readonly record struct FingerJoint(int Bone, Vector3 Axis, float Curl, float Gather);
    private PersonTemperament _temperament;
    private float _armEnergy;
    internal float SocialInitiative => _temperament switch
    {
        PersonTemperament.Exuberant => 1.4f, PersonTemperament.Warm => 1.1f, PersonTemperament.Curious => .92f, _ => .58f
    };
    private const int RecentSceneLimit = 14;
    private sealed record AppearanceResources(string Asset, PackedScene Scene)
    {
        internal Dictionary<(StringName Mesh, int Surface), StandardMaterial3D> Materials { get; } = [];
    }
    private static readonly LinkedList<AppearanceResources> RecentScenes = [];
    private static (string Asset, string Path)? _pendingAppearance;
    private static readonly Lazy<Dictionary<string, List<FaceRotation>>> FacePoses = new(LoadFacePoses);
    public void Build(StoreGame game, int profile, bool shopkeeper = false, bool ambient = false, int? appearance = null)
    {
        _game = game; _profile = profile; IsShopkeeper = shopkeeper; _ambient = ambient; _showroom = GetParent() as RivalShowroom;
        AppearanceId = shopkeeper ? -1 : appearance ?? game.Cast.ChooseVisitor();
        var look = shopkeeper ? CharacterCast.Owner : CharacterCast.Get(AppearanceId);
        AppearanceAsset = look.Asset;
        _personality = shopkeeper ? 0 : AppearanceId;
        _temperament = shopkeeper || CharacterCast.StaffOnly(AppearanceId) ? PersonTemperament.Warm :
            (PersonTemperament)((AppearanceId * 31 + AppearanceId / 5) % 4);
        _armEnergy = _temperament switch { PersonTemperament.Reserved => .72f, PersonTemperament.Exuberant => 1.23f, _ => 1 };
        ClaimAppearance();
        var pace = look.Pace;
        _walkSpeed = ShopperMotion.CruiseSpeed(profile, shopkeeper) * (shopkeeper ? 1 : pace);
        _cadenceScale = ShopperMotion.CadenceScale(profile) * (shopkeeper ? 1.14f : 1.06f) * pace;
        _clock = _personality * 1.73f;
        var appearanceResources = LoadAppearance(look.Asset);
        _visual = appearanceResources.Scene.Instantiate<Node3D>(); AddChild(_visual);
        _flowingHair = _visual.FindChild("FlowingHair", true, false) as MeshInstance3D;
        _rig = _visual.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
        for (var i = 0; i < _rig.GetBoneCount(); i++) _bones[_rig.GetBoneName(i)] = i;
        _lowerSpineRest = _rig.GetBoneGlobalRest(_bones["spine05"]).Origin;
        _upperSpineRest = _rig.GetBoneGlobalRest(_bones["spine04"]).Origin;
        _leftLeg = MakeLeg("L"); _rightLeg = MakeLeg("R");
        _strideScale = ShopperMotion.LegScale(_leftLeg.Hip, _leftLeg.Foot);
        _hipClearance = (look.Build == CharacterBuild.Fuller ? .254f : .223f) * _strideScale;
        _groundOffset = Math.Min(_leftLeg.Foot.Y, _rightLeg.Foot.Y) - .075f;
        _expressions = FacePoses.Value.Where(binding => _bones.ContainsKey(binding.Key))
            .Select(binding => new FaceBinding(_bones[binding.Key], [.. binding.Value])).ToArray();
        var uniform = CharacterCast.StaffOnly(AppearanceId) ? CharacterCast.Uniform(AppearanceId) : default;
        foreach (var mesh in _visual.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D source) continue;
                var key = (mesh.Name, i);
                if (appearanceResources.Materials.TryGetValue(key, out var shared))
                {
                    mesh.SetSurfaceOverrideMaterial(i, shared);
                    continue;
                }
                var m = (StandardMaterial3D)source.Duplicate();
                m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                if (mesh.Name == "Clothing")
                {
                    m.AlbedoColor = look.Clothes;
                    if (m.NormalTexture == null) SetDetailNormal(m, DetailMaps.Fabric, .28f);
                }
                switch (mesh.Name.ToString())
                {
                    case "UniformShirt": m.AlbedoColor = uniform.Shirt; SetDetailNormal(m, DetailMaps.Fabric, .22f); break;
                    case "UniformTrousers": m.AlbedoColor = uniform.Trousers; SetDetailNormal(m, DetailMaps.Fabric, .22f); break;
                    case "UniformBadge": m.AlbedoColor = uniform.Badge; m.Metallic = .22f; m.Roughness = .35f; break;
                }
                if (mesh.Name == "Skin")
                {
                    m.AlbedoColor = look.Skin;
                    m.Roughness = shopkeeper ? .61f : .65f;
                    m.SubsurfScatterEnabled = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";
                    m.SubsurfScatterStrength = .065f;
                    m.SubsurfScatterSkinMode = true;
                    SetDetailNormal(m, DetailMaps.Skin, look.Age == CharacterAge.Senior ? .26f : .18f);
                }
                if (mesh.Name == "eyebrow001" && look.Hairstyle is ("bald" or "receding"))
                    m.AlbedoColor = Colors.White.Lerp(look.Hair, .35f);
                if (mesh.Name == "Eyes") { m.Roughness = .23f; m.AlbedoColor = look.Eyes; }
                if (mesh.Name.ToString() is "Hair" or "FlowingHair" or "long01")
                {
                    m.AlbedoColor = look.Hair;
                    if (look.Age == CharacterAge.Senior) m.AlbedoColor = look.Hair.Lightened(.10f);
                    if (!shopkeeper) m.VertexColorUseAsAlbedo = true;
                    m.Roughness = look.Hairstyle == "receding" ? .88f : .70f;
                    m.MetallicSpecular = .34f;
                }
                appearanceResources.Materials.Add(key, m);
                mesh.SetSurfaceOverrideMaterial(i, m);
            }
        // Shoes follow the anatomical foot bones rather than sliding under the legs.
        foreach (var side in new[] { "L", "R" })
        {
            var bone = _bones["foot_" + side];
            var attach = new BoneAttachment3D { BoneIdx = bone }; _rig.AddChild(attach);
            var sneaker = look.Outfit is "sport" or "track" or "denim";
            var shoeSize = new Vector3(sneaker ? .134f : .126f, .079f, .296f);
            var color = look.Outfit switch { "track" or "sport" => "cdd0cd", "denim" => "c7b3a1", "dress" => "806154",
                "casual" => "665d54", _ => "343431" };
            Geometry.RoundedBox(attach, "Shoe", shoeSize * _strideScale,
                new Vector3(0, -.031f, .090f) * _strideScale, StoreVisuals.Mat(color), .032f);
            Geometry.RoundedBox(attach, "Sole", new Vector3(shoeSize.X, .018f, shoeSize.Z) * _strideScale,
                new Vector3(0, -.067f, .090f) * _strideScale, StoreVisuals.Mat(sneaker ? "a5aba9" : "332d2b"), .008f);
        }
        var hand = new BoneAttachment3D { BoneIdx = _bones["wrist_L"] }; _rig.AddChild(hand);
        _bag = Geometry.Group(hand, "ShoppingBag", new(0, -.22f, .01f));
        Geometry.RoundedBox(_bag, "Paper", new(.23f, .3f, .12f), Vector3.Zero, StoreVisuals.Mat("bd9c72"), .008f);
        var ring = Geometry.Ring(_bag, "Handle", .065f, .005f, new(0, .17f, 0), StoreVisuals.Mat("765b3e")); ring.RotationDegrees = new(90, 0, 0);
        _bag.Visible = false;
        if (!ambient) _thought = FloatingLabel.Create(this, game.FloatingLabels, game.Camera, "Thought", "", new(0, 2.02f * _strideScale, 0), 13);
        Position = _game.Navigation.Entrance; _routePosition = Position;
        Rotation = new(0, Mathf.Atan2(-Position.X, -Position.Z), 0); _previousYaw = Rotation.Y;
        _leftArm = MakeArm("L"); _rightArm = MakeArm("R");
        _cargo = Geometry.Group(_visual, "ReplacementBox", new(0, 1.04f * _strideScale, .34f));
        Geometry.RoundedBox(_cargo, "Carton", new(.39f, .26f, .3f), Vector3.Zero, StoreVisuals.Mat("bc9f77"), .008f);
        Geometry.Box(_cargo, "Tape", new(.04f, .004f, .3f), new(0, .132f, 0), StoreVisuals.Mat("e5d8b8"));
        _cargoText = Geometry.Text(_cargo, "Contents", "", new(0, 0, .153f), .0015f, new("354c3f"), 22);
        _cargo.Visible = false;
        _voice = new PersonVoice(this, game.Audio, profile, look.Feminine, shopkeeper, pace, ambient);
        Animate(0, 0);
    }

    private static AppearanceResources LoadAppearance(string asset)
    {
        for (var node = RecentScenes.First; node != null; node = node.Next)
        {
            if (node.Value.Asset != asset) continue;
            RecentScenes.Remove(node);
            RecentScenes.AddFirst(node);
            return node.Value;
        }
        var path = AppearancePath(asset);
        var scene = _pendingAppearance is { } pending && pending.Asset == asset ?
            FinishPreload(pending.Path) : GD.Load<PackedScene>(path);
        return RememberAppearance(asset, scene ?? GD.Load<PackedScene>(path));
    }

    private static string AppearancePath(string asset) => $"res://Assets/Customer/Avatars/{asset}.glb";

    private static PackedScene? FinishPreload(string path)
    {
        _pendingAppearance = null;
        return ResourceLoader.LoadThreadedGet(path) as PackedScene;
    }

    private static AppearanceResources RememberAppearance(string asset, PackedScene scene)
    {
        var appearance = new AppearanceResources(asset, scene);
        RecentScenes.AddFirst(appearance);
        if (RecentScenes.Count > RecentSceneLimit) RecentScenes.RemoveLast();
        return appearance;
    }

    internal static void PreloadNextVisitor(string? next)
    {
        if (_pendingAppearance is { } pending)
        {
            var status = ResourceLoader.LoadThreadedGetStatus(pending.Path);
            if (status == ResourceLoader.ThreadLoadStatus.InProgress) return;
            var scene = FinishPreload(pending.Path);
            if (scene != null) RememberAppearance(pending.Asset, scene);
        }
        if (next == null) return;
        foreach (var appearance in RecentScenes)
            if (appearance.Asset == next) return;
        var path = AppearancePath(next);
        if (ResourceLoader.LoadThreadedRequest(path, "PackedScene") == Error.Ok)
            _pendingAppearance = (next, path);
    }

    internal static void DrainAppearancePreload()
    {
        if (_pendingAppearance is { } pending)
            FinishPreload(pending.Path);
    }

    private static Dictionary<string, List<FaceRotation>> LoadFacePoses()
    {
        var poses = new Dictionary<string, List<FaceRotation>>();
        var resource = Godot.FileAccess.GetFileAsString("res://Assets/Customer/expression-poses.json");
        foreach (var group in Json.ParseString(resource).AsGodotDictionary())
        {
            if (!Enum.TryParse<FaceChannel>(group.Key.AsString(), out var channel)) continue;
            foreach (var entry in group.Value.AsGodotDictionary())
            {
                var name = entry.Key.AsString();
                if (!poses.TryGetValue(name, out var rotations)) poses[name] = rotations = [];
                var q = entry.Value.AsGodotArray();
                rotations.Add(new(channel, new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]).Normalized()));
            }
        }
        return poses;
    }
    public void React(PersonBeat beat, Vector3? target = null, VoiceLine? line = null, float delay = 0)
    {
        _expression.Start(beat, target); ExpressionsStarted++;
        _voice?.Request(line, delay);
    }
    internal bool HasSocialBeat => _expression.Active && _expression.Beat is not (PersonBeat.Admire or PersonBeat.Work or PersonBeat.Concern);
    internal float SmilingEyeClosure => _smilingEyes;
    private readonly List<PersonActor> _nearbyPeople = [];
    private int _routePriority;
    internal int RoutePriority
    {
        get => _routePriority;
        set
        {
            _routePriority = value;
            if (value == 1)
                _walkSpeed = Mathf.Lerp(1.39f, 1.58f, Mathf.Clamp((_walkSpeed - .78f) / .57f, 0, 1));
        }
    }
    internal float WalkingPace => _walkSpeed;
    internal static float PedestrianSpacing(PersonActor first, PersonActor second) =>
        .37f + Mathf.Clamp((first._strideScale + second._strideScale - 2) * .14f, -.035f, .035f);
    public void PauseVoice(bool paused) => _voice?.SetPaused(paused);
    public void StopVoice() => _voice?.Stop();
    internal void ResetSocial()
    {
        StopVoice();
        _expression.Start(PersonBeat.Work, null, .2f);
        _expression.Advance(1);
        _social = default;
        _smilingEyes = 0;
        AttentionTarget = null;
    }
    internal ActorSave CaptureActor() => new(AppearanceId, _profile, SavePoint.Of(Position), Rotation.Y,
        SavePoint.Of(_routePosition), SavePoint.Of(_laneOffset), SavePoint.Of(_destination), _path.Select(SavePoint.Of).ToArray(),
        _scriptedCourse, RouteFailed, _remainingDistance, _moveSpeed, _blockedFor, _clock, _travel, _walk,
        _lastStepTravel, _stepCooldown, _bought, SavePoint.Of(AttentionTarget), SavePoint.Of(ReachTarget), SavePoint.Of(CarryTarget),
        GestureAmount, _carryBlend, SavePoint.Of(_cargo.Position), SavePoint.Of(_headPose), _hairSway, _smilingEyes,
        _expression.Capture(), _voice?.Capture(), _ambient ? "" : _thought.Text,
        _yieldTo is { } target && GodotObject.IsInstanceValid(target) ? target.AppearanceId : null, SavePoint.Of(_yieldSpot));

    internal void RestoreActor(ActorSave saved)
    {
        PlaceAt(saved.Position.Value);
        Rotation = new(0, saved.Yaw, 0); _previousYaw = saved.Yaw;
        _routePosition = saved.RoutePosition.Value; _laneOffset = saved.LaneOffset.Value; _destination = saved.Destination?.Value;
        foreach (var point in saved.Path) _path.Enqueue(point.Value);
        _routeRevision = _game.Navigation.Revision;
        _scriptedCourse = saved.Scripted; RouteFailed = saved.RouteFailed;
        _remainingDistance = saved.Remaining; _moveSpeed = saved.MoveSpeed; _blockedFor = saved.BlockedFor;
        _clock = saved.Clock; _travel = saved.Travel; _walk = saved.Walk;
        _lastStepTravel = saved.LastStep; _stepCooldown = saved.StepCooldown; _bought = saved.Bought;
        AttentionTarget = saved.Attention?.Value; ReachTarget = saved.Reach?.Value; CarryTarget = saved.CarryTarget?.Value;
        GestureAmount = saved.Gesture; _carryBlend = saved.CarryBlend; _cargo.Position = saved.CargoPosition.Value;
        _headPose = saved.HeadPose.Value; _hairSway = saved.HairSway; _smilingEyes = saved.SmilingEyes;
        _expression.Restore(saved.Expression); _social = _expression.Sample(_temperament);
        _voice?.Restore(saved.Voice);
        Say(saved.Thought);
        Animate(0, _walk);
    }
    internal void RestoreYield(ActorSave saved, IReadOnlyDictionary<int, PersonActor> actors)
    {
        _yieldTo = saved.YieldTo is { } id ? actors.GetValueOrDefault(id) : null;
        _yieldSpot = _yieldTo == null ? null : saved.YieldSpot?.Value;
    }
    public override void _ExitTree() { ReleaseAppearance(); _voice?.Release(); }

    internal void ClaimAppearance()
    {
        if (_appearanceClaimed || AppearanceId < 0) return;
        _game.Cast.Claim(AppearanceId);
        _appearanceClaimed = true;
    }

    internal void ReleaseAppearance()
    {
        if (!_appearanceClaimed) return;
        _game.Cast.Release(AppearanceId);
        _appearanceClaimed = false;
    }

    private static class DetailMaps
    {
        internal static readonly Texture2D Skin = GD.Load<Texture2D>("res://Assets/Customer/skin_detail_normal.png");
        internal static readonly Texture2D Fabric = GD.Load<Texture2D>("res://Assets/Customer/fabric_detail_normal.png");
    }

    private static void SetDetailNormal(StandardMaterial3D material, Texture2D normal, float strength)
    {
        material.NormalEnabled = true;
        material.NormalTexture = normal;
        material.NormalScale = strength;
    }
    private void AdvanceExpression(float realDelta)
    {
        _expression.Advance(realDelta);
        _social = _social.Blend(_expression.Sample(_temperament), 1 - Mathf.Exp(-17 * realDelta));
        _stepCooldown = Mathf.Max(0, _stepCooldown - realDelta);
        _voice?.Advance(realDelta);
    }
    public override void _Process(double delta)
    {
        var real = Mathf.Min((float)delta, .1f);
        var dt = ShopperMotion.WalkingTime(real, _game.Speed);
        var walking = StepPerson(dt);
        if (!_ambient) { Animate(dt, walking, dt > 0 ? real : 0); return; }
        if (dt <= 0) return;
        _poseSeconds += dt; _motionSeconds += walking * dt; _frameSeconds += real;
        if (_frameSeconds < 1f / 30 - .0001f) return;
        var view = _game.Camera;
        if (!view.IsPositionInFrustum(GlobalPosition + Vector3.Up) && _frameSeconds < .18f) return;
        Animate(_poseSeconds, _motionSeconds / _poseSeconds, _frameSeconds);
        _poseSeconds = _motionSeconds = _frameSeconds = 0;
    }
    protected float StepPerson(float dt)
    {
        _clock += dt;
        if (dt <= 0) return 0;
        _nearbyPeople.Clear();
        foreach (var actor in _showroom?.MovingArea ?? _game.People)
            if (actor != this && !actor.Finished && actor.Visible && Position.DistanceSquaredTo(actor.Position) < 6.25f)
                _nearbyPeople.Add(actor);
        if (!_scriptedCourse && IsWalking && _routeRevision != _game.Navigation.Revision && _destination is { } goal) WalkTo(goal);
        var previous = Position;
        var yielding = FindYieldSpot();
        if (yielding is { } aside)
        {
            var step = Position.MoveToward(aside, _walkSpeed * .74f * dt);
            if (CanStep(Position, step) && ClearPeople(Position, step))
            {
                var toSide = aside - Position;
                var facing = Mathf.Atan2(toSide.X, toSide.Z);
                Rotation = new(0, Mathf.LerpAngle(Rotation.Y, facing, 1 - Mathf.Exp(-5 * dt)), 0);
                Position = step;
                _laneOffset = Position - _routePosition;
            }
            _moveSpeed = 0;
        }
        else if (IsWalking) Move(dt);
        else
        {
            _moveSpeed = Mathf.MoveToward(_moveSpeed, 0, dt * 3.8f);
            var settled = _routePosition + _laneOffset.MoveToward(Vector3.Zero, dt * .55f);
            if (CanStep(Position, settled) && ClearPeople(Position, settled))
            {
                Position = settled;
                _laneOffset = settled - _routePosition;
            }
        }
        var distance = Position.DistanceTo(previous); _travel += distance;
        if (!_ambient && _travel - _lastStepTravel >= ShopperMotion.StrideLength * _strideScale * _cadenceScale * .5f && _stepCooldown <= 0)
        { _game.Audio.Play(ShopSound.Step, Position); _lastStepTravel = _travel; _stepCooldown = .13f; }
        return Mathf.Clamp(distance / (dt * _walkSpeed * .82f), 0, 1);
    }
#if DEBUG
    internal void StepTrafficForTest(float dt) => StepPerson(dt);
#endif
    public void PlaceAt(Vector3 position)
    {
        Position = _routePosition = position;
        _laneOffset = Vector3.Zero;
        _yieldTo = null; _yieldSpot = null;
        _path.Clear(); _destination = null;
        _remainingDistance = _moveSpeed = _blockedFor = _detourRetry = 0;
        RouteFailed = false;
    }
    public bool ConsumeRouteFailure() { var failed = RouteFailed; RouteFailed = false; return failed; }
    public void Stop() => PlaceAt(Position);
    internal void OrientToward(Vector3 target) { var d = target - Position; Rotation = new(0, Mathf.Atan2(d.X, d.Z), 0); }
    internal void MarkPurchased() { HasBasket = false; _bought = true; }
    internal void ResetPurchase() { HasBasket = false; _bought = false; }
    public void Say(string text) { if (!_ambient) _thought.Text = text; }
    protected void SetThoughtColor(Color color) { if (!_ambient) _thought.SetTextColor(color); }
    public void SetCargo(string? contents)
    { CarryingStock = contents != null; _cargoText.Text = contents ?? ""; }
    private ArmRig MakeArm(string side)
    {
        var a = _bones["upperarm01_" + side]; var b = _bones["lowerarm01_" + side]; var c = _bones["wrist_" + side];
        var fingers = new List<FingerJoint>();
        foreach (var (name, bone) in _bones)
        {
            if (!name.StartsWith("finger") || !name.EndsWith("_" + side)) continue;
            var children = _rig.GetBoneChildren(bone);
            if (children.Length == 0) continue;
            var forward = (_rig.GetBoneGlobalRest(children[0]).Origin - _rig.GetBoneGlobalRest(bone).Origin).Normalized();
            var axis = forward.Cross(PersonPose.RestPalm);
            if (axis.LengthSquared() < .001f) continue;
            var firstJoint = name.Contains("-1_");
            var curl = name[6] switch { '1' => .13f, '2' => .18f, '3' => .24f, '4' => .30f, _ => .35f };
            var gather = !firstJoint ? 0 : (side == "L" ? 1 : -1) *
                (name[6] switch { '1' => .28f, '2' => .13f, '3' => 0, '4' => -.09f, _ => -.17f });
            fingers.Add(new(bone, axis.Normalized(), curl, gather));
        }
        return new(a, b, c, _rig.GetBoneGlobalRest(a).Origin, _rig.GetBoneGlobalRest(b).Origin,
            _rig.GetBoneGlobalRest(c).Origin, [.. fingers]);
    }
    private void PoseArm(ArmRig arm, bool right, Vector3 relaxed, float phase, Quaternion chest, Vector3 shoulder)
    {
        var side = right ? -1 : 1;
        var bag = !right && _bought && !CarryingStock;
        var length = arm.Shoulder.DistanceTo(arm.Elbow) + arm.Elbow.DistanceTo(arm.Hand);
        var swing = ShopperMotion.ArmSwing(phase, right, bag, _walk * _armEnergy) * _strideScale;
        var hanging = new Vector3(side * .046f, -length, .022f);
        var drop = hanging + swing + relaxed * (1 - _walk * .7f);
        var flex = .997f - .014f * Mathf.Clamp((swing.Z + .018f * _walk) / .16f, 0, 1);
        var hand = arm.Shoulder + drop.Normalized() * (length * flex);
        var reach = right ? GestureAmount : 0;
        var socialWeight = bag ? 0 : (1 - _walk * .86f) * (1 - _carryBlend) * (1 - reach);
        var wave = right ? _social.Wave * socialWeight : 0;
        var age = _expression.Age;
        var waveTarget = arm.Shoulder + new Vector3(-.26f + Mathf.Sin(age * 8) * .042f, .16f + Mathf.Sin(age * 5) * .036f, .23f);
        hand = hand.Lerp(waveTarget, wave);
        var leads = right == (_personality % 3 != 1);
        var explain = (leads ? _social.Lead : _social.Support) * socialWeight;
        hand += new Vector3(side * (.13f + Mathf.Sin(age * 4.3f) * .047f),
            .34f + Mathf.Sin(age * 4.8f + side) * .065f, .31f) * explain;
        var hold = _cargo.Position + new Vector3(side * .205f, -.045f, -.075f);
        var inverseChest = chest.Inverse();
        if (_carryBlend > .001f)
            hand = hand.Lerp(arm.Shoulder + inverseChest * (hold - shoulder), _carryBlend);
        if (reach > 0)
        {
            var target = arm.Hand + new Vector3(-.03f, .12f, .18f);
            if (ReachTarget is { } world)
            {
                // The task target is under the fingers. Keep the wrist behind it.
                var tip = ToLocal(world) - _visual.Position;
                var fingers = new Vector3(.04f, -.32f, 1).Normalized();
                target = arm.Shoulder + inverseChest * (tip - fingers * .12f * _strideScale - shoulder);
            }
            hand = hand.Lerp(target, reach);
        }
        var worldHand = shoulder + chest * (hand - arm.Shoulder);
        var task = Mathf.Max(Mathf.Max(wave, explain), Mathf.Max(_carryBlend, reach));
        var safe = PersonPose.ClearArmTarget(worldHand, shoulder, side, _hipClearance, _strideScale, task);
        hand += inverseChest * (safe - worldHand);
        var pose = PersonPose.SolveArm(arm.Shoulder, arm.Elbow, arm.Hand, hand);
        var wrist = PersonPose.OpenHand(pose.ForearmDirection, new(-side, 0, bag ? .04f : .17f));
        if (wave > .001f)
            wrist = wrist.Slerp(PersonPose.OpenHand(new Vector3(Mathf.Sin(age * 8) * .26f, 1, .14f), Vector3.Back),
                Mathf.SmoothStep(.08f, .72f, wave));
        if (explain > .001f)
            wrist = wrist.Slerp(PersonPose.OpenHand(new Vector3(side * .40f, -.11f, 1), new(side * .48f, 1, .20f)), explain);
        if (_carryBlend > .001f)
            wrist = wrist.Slerp(inverseChest * PersonPose.OpenHand(new(0, -.18f, 1), new(-side, .24f, 0)), _carryBlend);
        if (reach > 0)
            wrist = wrist.Slerp(inverseChest * PersonPose.OpenHand(new Vector3(.04f, -.32f, 1), Vector3.Down), reach);
        _rig.SetBonePoseRotation(arm.Upper, pose.Upper);
        _rig.SetBonePoseRotation(arm.Lower, pose.Lower);
        _rig.SetBonePoseRotation(arm.Wrist, PersonPose.AlignWrist(pose, wrist));
        var curl = Mathf.Lerp(1, .22f, Mathf.Max(wave, explain));
        if (bag) curl = 1.55f;
        if (Mathf.Abs(arm.LastCurl - curl) < .005f) return;
        arm.LastCurl = curl;
        foreach (var finger in arm.Fingers)
            _rig.SetBonePoseRotation(finger.Bone, new Quaternion(Vector3.Back, finger.Gather * Mathf.Min(1, curl)) *
                new Quaternion(finger.Axis, finger.Curl * curl));
    }
    private void Move(float dt)
    {
        var target = _path.Peek();
        var direction = (target - Position).Normalized();
        if (_laneOffset != Vector3.Zero && !CanStep(Position, target))
        {
            // Rejoin the route from the side of the aisle after letting someone pass.
            if (CanStep(Position, _routePosition)) target = _routePosition;
            direction = (target - Position).Normalized();
        }
        var acceleration = RoutePriority switch { 2 => 5.5f, 1 => 4.9f, _ => 3.8f };
        var remaining = _remainingDistance + (_laneOffset.IsZeroApprox() ? 0 : Position.DistanceTo(target));
        var desiredSpeed = Mathf.Min(_walkSpeed, Mathf.Sqrt(2 * acceleration * remaining));
        var heading = Mathf.Atan2(direction.X, direction.Z);
        var turn = Mathf.Abs(Mathf.AngleDifference(Rotation.Y, heading));
        desiredSpeed *= 1 - .62f * Mathf.SmoothStep(.55f, Mathf.Pi, turn);
        var close = 1.05f;
        foreach (var actor in _nearbyPeople)
        {
            // Slow only for people in the path, including a stationary person at the destination.
            var offset = actor.Position - Position;
            var ahead = offset.Dot(direction);
            if (ahead > 0 && ahead < close && (offset - direction * ahead).LengthSquared() < .43f * .43f)
                close = ahead;
        }
        desiredSpeed *= Mathf.Lerp(.40f, 1, Mathf.SmoothStep(.36f, 1.05f, close));
        _moveSpeed = Mathf.MoveToward(_moveSpeed, desiredSpeed, dt * acceleration);
        var candidate = Position.MoveToward(target, _moveSpeed * dt);
        if (!CanMoveTo(candidate))
        {
            _blockedFor += dt;
            _detourRetry -= dt;
            _moveSpeed = 0;
            if (_blockedFor > .42f && _detourRetry <= 0)
            {
                _detourRetry = .58f;
                if (!TryDetour(target, direction) && _blockedFor > 1.2f && !_scriptedCourse &&
                    _destination is { } goal && _game.Navigation.Path(Position, goal, ClearPeople) is { Count: > 0 } route)
                    Follow(ShopperMotion.RoundCorners(Position, route, (a, b) => CanStep(a, b) && ClearPeople(a, b)), goal);
            }
            return;
        }
        if (candidate.DistanceSquaredTo(Position) < .00000001f && Position.DistanceSquaredTo(target) > .000001f) return;
        _blockedFor = _detourRetry = 0;
        Position = candidate;
        if (target == _path.Peek())
        {
            _remainingDistance = Math.Max(0, _remainingDistance + candidate.DistanceTo(target) - _routePosition.DistanceTo(target));
            _routePosition = candidate;
            _laneOffset = Vector3.Zero;
            if (candidate.DistanceSquaredTo(target) < .000001f) _path.Dequeue();
        }
        else _laneOffset = candidate - _routePosition;
        Rotation = new(0, Mathf.LerpAngle(Rotation.Y, heading, 1 - Mathf.Exp(-(IsShopkeeper ? 8 : 6) * dt)), 0);
    }
    private bool CanMoveTo(Vector3 point) => CanStep(Position, point) && ClearPeople(Position, point);

    private bool TryDetour(Vector3 target, Vector3 direction)
    {
        var ahead = Position + direction * Math.Min(1.40f, Position.DistanceTo(target));
        if (ClearPeople(Position, ahead)) return false;
        var side = Vector3.Up.Cross(direction);
        foreach (var width in DetourWidths)
        for (var sign = 1; sign >= -1; sign -= 2)
        {
            var lateral = side * (width * sign);
            var entry = Position + lateral + direction * .10f;
            var exit = ahead + lateral;
            if (!CanMoveTo(entry) || !CanStep(entry, exit) || !ClearPeople(entry, exit) ||
                !CanStep(exit, ahead) || !ClearPeople(exit, ahead)) continue;
            var route = new List<Vector3> { entry, exit, ahead };
            route.AddRange(_path);
            Follow(route, _destination ?? target);
            return true;
        }
        return false;
    }
    private static readonly float[] DetourWidths = [.52f, .76f];

    private bool ClearPeople(Vector3 from, Vector3 to)
    {
        var travel = to - from;
        if (travel.LengthSquared() < .00000001f) return true;
        foreach (var actor in _nearbyPeople)
        {
            if (!ShopperMotion.HasBodyClearance(from, to, actor.Position, PedestrianSpacing(this, actor))) return false;
        }
        return true;
    }

    private Vector3? FindYieldSpot()
    {
        if (CanYield && _yieldSpot is { } spot && _yieldTo is { } mover && GodotObject.IsInstanceValid(mover) &&
            mover.TryTrafficDirection(out var travel) && mover.Position.DistanceSquaredTo(_routePosition) < 2.2f * 2.2f &&
            (_routePosition - mover.Position).Dot(travel) > -.40f &&
            (Position.DistanceSquaredTo(spot) < .0004f || CanMoveTo(Position.MoveToward(spot, .06f))))
            return spot;
        _yieldTo = null;
        _yieldSpot = null;
        if (!CanYield) return null;
        foreach (var actor in _nearbyPeople)
        {
            if (!actor.TryTrafficDirection(out var direction) || !ShouldYieldTo(actor, direction)) continue;
            var relative = Position - actor.Position;
            var ahead = relative.Dot(direction);
            var side = Vector3.Up.Cross(direction);
            var lateral = relative.Dot(side);
            if (ahead is < .015f or > 1.40f || Math.Abs(lateral) > .47f) continue;
            if (actor._yieldSpot == null && actor._path.TryPeek(out var goal) && (goal - actor.Position).Dot(direction) < ahead - .38f)
                continue;
            var preferred = lateral < 0 ? -1f : 1f;
            foreach (var width in YieldWidths)
            for (var sign = preferred; sign != 0; sign = sign == preferred ? -preferred : 0)
            {
                var point = Position + side * (sign * width - lateral) + direction * .12f;
                if (CanMoveTo(point)) return YieldTo(actor, point);
            }
            // In a narrow aisle, back away toward the next opening so the approaching person can pass.
            if (ahead < .84f)
            {
                foreach (var depth in RetreatDistances)
                {
                    var drift = side * Mathf.Clamp(preferred * .22f - lateral, -.22f, .22f);
                    var retreat = Position + direction * depth;
                    if (!CanMoveTo(retreat + drift)) continue;
                    return YieldTo(actor, retreat + drift);
                }
                foreach (var depth in RetreatDistances)
                {
                    var retreat = Position + direction * depth;
                    if (CanMoveTo(retreat)) return YieldTo(actor, retreat);
                }
            }
        }
        return null;
    }
    private static readonly float[] YieldWidths = [.58f, .75f, .43f];
    private static readonly float[] RetreatDistances = [.85f, .52f, .29f];

    private Vector3 YieldTo(PersonActor actor, Vector3 point)
    {
        _yieldTo = actor;
        _yieldSpot = point;
        return point;
    }

    private bool TryTrafficDirection(out Vector3 direction)
    {
        var goal = _yieldSpot ?? (_path.TryPeek(out var waypoint) ? waypoint : Position);
        direction = (goal - Position).Normalized();
        return direction.LengthSquared() > .5f && Position.DistanceSquaredTo(goal) > .0016f;
    }

    private bool CanYield => this is not Shopper { InOwnerConversation: true } and not Shopper { State: Shopper.Activity.Paying }
        and not Shopper { ReceivingSalesHelp: true } && GestureAmount <= .05f &&
        (_showroom == null ? !_game.HoldsServicePosition(this) : !_showroom.HoldsServicePosition(this));

    private bool ShouldYieldTo(PersonActor mover, Vector3 direction)
    {
        var leader = mover;
        for (var hops = 0; hops < 9 && leader._yieldTo is { } next && GodotObject.IsInstanceValid(next); hops++)
        {
            if (next == this) return false;
            leader = next;
        }
        if (mover.RoutePriority != RoutePriority)
            return mover.RoutePriority > RoutePriority;
        if (!IsWalking || !mover.CanYield) return true;
        var own = (_path.Peek() - Position).Normalized();
        if (own.Dot(direction) > .65f) return false;
        return mover.AppearanceId < AppearanceId || _blockedFor > 1.05f && mover.IsYielding;
    }
    private bool CanStep(Vector3 from, Vector3 to) => _showroom?.CanStep(from, to) ??
        (_scriptedCourse ? _game.Navigation.CanCrossEntrance(from, to) : _game.Navigation.CanStep(from, to));

    public bool WalkTo(Vector3 target)
    {
        _scriptedCourse = false;
        _routeRevision = _game.Navigation.Revision;
        var path = _game.Navigation.Path(Position, target);
        if (path == null) { _path.Clear(); _destination = null; RouteFailed = true; return false; }
        Follow(ShopperMotion.RoundCorners(Position, path, _game.Navigation.IsSegmentClear), target);
        return true;
    }
    internal void WalkCourse(params Vector3[] course)
    {
        _scriptedCourse = true;
        Follow(ShopperMotion.RoundCorners(Position, course, CanStep), course[^1]);
    }

    private void Follow(IEnumerable<Vector3> course, Vector3 target)
    {
        _path.Clear(); RouteFailed = false;
        _blockedFor = _detourRetry = 0;
        _routePosition = Position; _laneOffset = Vector3.Zero; _remainingDistance = 0; _destination = target;
        var previous = Position;
        foreach (var point in course)
        {
            if (previous.DistanceTo(point) < .001f) continue;
            _path.Enqueue(point); _remainingDistance += previous.DistanceTo(point); previous = point;
        }
    }
    internal void FaceWorld(Vector3 point, float dt) => Face(GetParentNode3D()?.ToLocal(point) ?? point, dt);
    public void Face(Vector3 point, float dt)
    { var d = point - Position; Rotation = new(0, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(d.X, d.Z), 1 - Mathf.Exp(-3 * dt)), 0); }
    private void Pose(string name, Vector3 euler) { if (_bones.TryGetValue(name, out var b)) _rig.SetBonePoseRotation(b, Basis.FromEuler(euler).GetRotationQuaternion()); }
    private Leg MakeLeg(string side)
    {
        var hip = _bones["upperleg01_" + side]; var knee = _bones["lowerleg01_" + side]; var foot = _bones["foot_" + side];
        return new(hip, knee, foot, _rig.GetBoneGlobalRest(hip).Origin, _rig.GetBoneGlobalRest(knee).Origin, _rig.GetBoneGlobalRest(foot).Origin);
    }
    private void PoseLeg(Leg leg, bool right, Vector3 body)
    {
        var foot = ShopperMotion.Foot(_travel, right, _strideScale, _cadenceScale);
        var target = leg.Foot + new Vector3(0, foot.Lift, foot.Forward) * _walk - body;
        var width = Mathf.Lerp(.14f, .087f, _walk) * _strideScale;
        target.X += (right ? -width : width) - leg.Foot.X;
        target.Z += (right ? -.012f : .012f) * (1 - _walk);
        var pose = ShopperMotion.SolveLeg(leg.Hip, leg.Knee, leg.Foot, target, foot.Pitch * _walk);
        _rig.SetBonePoseRotation(leg.HipBone, pose.Hip);
        _rig.SetBonePoseRotation(leg.KneeBone, pose.Knee);
        _rig.SetBonePoseRotation(leg.FootBone, pose.Ankle);
    }
    protected void Animate(float dt, float walking, float realDelta = 0)
    {
        if (realDelta > 0) AdvanceExpression(realDelta);
        _walk = Mathf.Lerp(_walk, walking, 1 - Mathf.Exp(-8 * dt));
        var phase = _travel / (ShopperMotion.StrideLength * _strideScale * _cadenceScale) * Mathf.Tau;
        var stride = Mathf.Sin(phase) * _walk;
        var idle = PersonPose.Relaxed(_clock, _personality, _temperament);
        if (_flowingHair != null && dt > 0)
        {
            var turn = Mathf.AngleDifference(_previousYaw, Rotation.Y) / dt; _previousYaw = Rotation.Y;
            var drift = Mathf.Sin(_clock * 1.3f) * .10f + Mathf.Sin(phase) * _walk * .30f - turn * .18f;
            _hairSway = Mathf.Lerp(_hairSway, Mathf.Clamp(drift, -.8f, .8f), 1 - Mathf.Exp(-5 * dt));
            _flowingHair.SetBlendShapeValue(0, Mathf.Max(0, _hairSway));
            _flowingHair.SetBlendShapeValue(1, Mathf.Max(0, -_hairSway));
            _flowingHair.SetBlendShapeValue(2, _walk * .25f + Mathf.Abs(_hairSway) * .18f);
        }
        _carryBlend = Mathf.Lerp(_carryBlend, CarryingStock ? 1 : 0, 1 - Mathf.Exp(-5 * dt));
        var warmth = IsShopkeeper ? new Vector3(Mathf.Sin(_clock * .6f) * .006f, 0, 0) : Vector3.Zero;
        var body = ShopperMotion.BodyOffset(_travel, _walk, _strideScale, _cadenceScale) + (idle.Body + warmth + _social.Body) * (1 - _walk);
        if (ReachTarget is { } low && low.Y < .6f) body.Y -= GestureAmount * .09f;
        var lowerBox = CarryTarget is { } placement ? .94f - ToLocal(placement).Y : 0;
        var crouch = Mathf.SmoothStep(0, .51f, lowerBox) * _carryBlend;
        body.Y -= crouch * .23f * _strideScale;
        _visual.Position = body + new Vector3(0, -_groundOffset, 0);
        var chest = new Vector3(0, 1.06f * _strideScale, .31f);
        var hold = CarryTarget is { } carry ? ToLocal(carry) - _visual.Position : chest;
        _cargo.Position = _cargo.Position.Lerp(CarryingStock ? hold : chest, 1 - Mathf.Exp(-10 * dt));
        PoseLeg(_leftLeg, false, body); PoseLeg(_rightLeg, true, body);
        var shoulderTurn = Mathf.Cos(phase) * _walk * _armEnergy;
        var torso = (idle.Torso + _social.Torso) * (1 - _walk * .72f) +
            new Vector3(GestureAmount * .07f + .038f * _walk + crouch * .39f, .094f * shoulderTurn, -.042f * stride);
        var shoulder = new Vector3(0, .038f * shoulderTurn, idle.Torso.Z * .35f);
        var lowerSpine = Basis.FromEuler(shoulder).GetRotationQuaternion();
        var chestRotation = lowerSpine * Basis.FromEuler(torso).GetRotationQuaternion();
        var pivot = _lowerSpineRest + lowerSpine * (_upperSpineRest - _lowerSpineRest);
        PoseArm(_leftArm, false, idle.LeftHand, phase, chestRotation, pivot + chestRotation * (_leftArm.Shoulder - _upperSpineRest));
        PoseArm(_rightArm, true, idle.RightHand, phase, chestRotation, pivot + chestRotation * (_rightArm.Shoulder - _upperSpineRest));
        Pose("spine04", torso);
        Pose("spine05", shoulder);
        var head = idle.Head + _social.Head;
        head -= new Vector3(.019f * _walk, torso.Y * .40f, torso.Z * .59f);
        if (IsShopkeeper) head.Z += .018f * (1 - _walk);
        var lookAt = _social.Weight > .05f ? _expression.LookAt ?? AttentionTarget : AttentionTarget;
        if (lookAt is { } target)
        {
            var local = ToLocal(target) - new Vector3(0, 1.55f * _strideScale, 0);
            head.X += Mathf.Clamp(-Mathf.Atan2(local.Y, new Vector2(local.X, local.Z).Length()), -.18f, .3f);
            head.Y += Mathf.Clamp(Mathf.Atan2(local.X, local.Z), -.42f, .42f);
        }
        _headPose = _headPose.Lerp(head, 1 - Mathf.Exp(-3 * dt));
        Pose("neck01", _headPose * .25f); Pose("head", _headPose * .75f);
        var blink = _clock % (4.05f + _personality % 7 * .29f);
        var amount = blink < .18f ? Mathf.Sin(blink / .18f * Mathf.Pi) : 0;
        var smile = Mathf.Clamp((IsShopkeeper ? .35f + idle.Smile * .26f : _bought ? .35f : idle.Smile) + _social.Smile, 0, .85f);
        var talking = IsSpeaking ? Mathf.Max(.34f, MouthAmount) : MouthAmount;
        _smilingEyes = Mathf.Lerp(_smilingEyes, _expression.SmilingEyes(smile, talking, IsShopkeeper), 1 - Mathf.Exp(-14 * realDelta));
        amount = Mathf.Max(amount, _smilingEyes);
        foreach (var (bone, expressions) in _expressions)
        {
            var q = Quaternion.Identity;
            foreach (var (channel, value) in expressions)
                q *= Quaternion.Identity.Slerp(value, channel switch { FaceChannel.BlinkL or FaceChannel.BlinkR => amount,
                    FaceChannel.Smile => smile, FaceChannel.Talk => MouthAmount * .65f,
                    FaceChannel.BrowLift => _social.Brow * (1 - _smilingEyes), FaceChannel.Concern => _social.Concern, _ => 0 });
            _rig.SetBonePoseRotation(bone, q.Normalized());
        }
        _bag.Visible = _bought && !CarryingStock;
        _bag.Rotation = new(0, 0, stride * .025f);
        _cargo.Visible = CarryingStock;
    }
}
