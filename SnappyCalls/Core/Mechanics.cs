namespace SnappyCalls.Core;

internal enum PlayerRole { Support, Dps }
internal enum BossKind { Exdeath, Chaos, Kefka }
internal enum DebuffKind { Lightning, Drop, Acceleration }

internal enum Trigger
{
    ExDeathReal, ExDeathFake,
    LightningShort, LightningLong, DropShort, DropLong, AccelerationShort, AccelerationLong,
    InfernoReal, InfernoFake, TsunamiReal, TsunamiFake,
    ThunderReal, ThunderFake, BlizzardReal, BlizzardFake,
    LastThunderReal, LastThunderFake, LastBlizzardReal, LastBlizzardFake,
}

internal sealed record Selection(DebuffKind Kind, bool Short, bool Real);
internal sealed record Resolution(string Key, string Text, bool Spread = false, int Set = -1, DebuffKind? Debuff = null);

internal static class Mechanics
{
    internal static bool IsDebuff(Trigger trigger) => trigger is >= Trigger.LightningShort and <= Trigger.AccelerationLong;

    internal static Trigger DebuffTrigger(DebuffKind kind, bool shortTimer) => (kind, shortTimer) switch
    {
        (DebuffKind.Lightning, true) => Trigger.LightningShort,
        (DebuffKind.Lightning, false) => Trigger.LightningLong,
        (DebuffKind.Drop, true) => Trigger.DropShort,
        (DebuffKind.Drop, false) => Trigger.DropLong,
        (DebuffKind.Acceleration, true) => Trigger.AccelerationShort,
        _ => Trigger.AccelerationLong,
    };

    internal static BossKind Boss(Trigger trigger) => trigger switch
    {
        Trigger.ExDeathReal or Trigger.ExDeathFake => BossKind.Exdeath,
        Trigger.InfernoReal or Trigger.InfernoFake or Trigger.TsunamiReal or Trigger.TsunamiFake => BossKind.Chaos,
        _ => BossKind.Kefka,
    };
}
