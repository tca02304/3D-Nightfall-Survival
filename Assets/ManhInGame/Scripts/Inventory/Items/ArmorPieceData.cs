using System;
using UnityEngine;

public enum ArmorSlot { Helmet, Pants, Torso, Boots }
public enum ArmorTier { Wolf, Steel, Gold, Mithril, Adamantite, Obamium, Chunkium }
[Serializable]
public sealed class ArmorPieceData
{
    public ArmorSlot slot;
    public ArmorTier tier;
    [Min(0)] public float defense;
}
