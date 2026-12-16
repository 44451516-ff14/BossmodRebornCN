namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class StayWithinLeylines(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Tracks
    {
        Goal
    }

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition def = new("杂项 AI：黑魔纹生效时留在纹内", "黑魔法师移动模块。", "AI", "Taurenkey", RotationModuleQuality.Basic, BitMask.Build(Class.BLM), 1000);

        def.Define(Tracks.Goal).As<EnabledByDefault>("Goal", "将黑魔纹设为 AI 移动的目标区域", renderer: typeof(DefaultOnRenderer))
            .AddOption(EnabledByDefault.Enabled, "启用")
            .AddOption(EnabledByDefault.Disabled, "禁用");

        return def;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        if (!Player.InCombat || Player.FindStatus(BLM.SID.CircleOfPower) != null || strategy.Option(Tracks.Goal).As<EnabledByDefault>() != EnabledByDefault.Enabled)
        {
            return;
        }

        foreach (var x in World.Actors)
        {
            if (x.OID == 0x179 && x.OwnerID == Player.InstanceID)
            {
                Hints.GoalZones.Add(AIHints.GoalSingleTarget(x.Position, 0.2f));
                return;
            }
        }
    }
}
