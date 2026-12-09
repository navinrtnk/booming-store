// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using System.Text.Json.Serialization;
using Godot;

namespace BoomingStore;

public enum KeeperCommandKind { Walk, Restock, Checkout, Stop, Chat, OfferDiscount }

/// <summary>The newest player instruction, held until the current customer or delivery finishes.</summary>
public sealed record KeeperCommand(KeeperCommandKind Kind, float X = 0, float Z = 0, int ItemId = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ulong ShopperId = 0)
{
    [JsonIgnore] public Vector3 Position => new(X, 0, Z);
    [JsonIgnore] public bool TargetsShopper => Kind is KeeperCommandKind.Chat or KeeperCommandKind.OfferDiscount;
    [JsonIgnore] public string Description => Kind switch
    { KeeperCommandKind.Walk => "walk to your chosen spot", KeeperCommandKind.Restock => "restock your chosen display", KeeperCommandKind.Checkout => "work at checkout",
      KeeperCommandKind.Chat => "chat with the customer", KeeperCommandKind.OfferDiscount => "offer the customer 5% off", _ => "stop" };
}
