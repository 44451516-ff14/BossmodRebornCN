namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class GoToPositional(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Tracks
    {
        Positional,
        EdgeBuffer
    }

    public enum EdgeBufferStrategy { None, Small, Medium, Large }

    private static readonly AI.AIConfig _config = Service.Config.Get<AI.AIConfig>();

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition def = new("杂项 AI：移动到指定身位", "与其他循环插件配合使用。", "AI", "erdelf", RotationModuleQuality.Basic, new(~0ul), 1000);

        def.Define(Tracks.Positional).As<Positional>("Positional", "身位")
            .AddOption(Positional.Any, "任意")
            .AddOption(Positional.Flank, "侧面")
            .AddOption(Positional.Rear, "背面")
            .AddOption(Positional.Front, "正面");

        def.Define(Tracks.EdgeBuffer).As<EdgeBufferStrategy>("EdgeBuffer", "身位边界余量", 20)
            .AddOption(EdgeBufferStrategy.None, "站在身位边界上")
            .AddOption(EdgeBufferStrategy.Small, "尽量站在身位边界内侧 0.5 米处")
            .AddOption(EdgeBufferStrategy.Medium, "尽量站在身位边界内侧 1.5 米处")
            .AddOption(EdgeBufferStrategy.Large, "尽量站在身位边界内侧 3 米处");

        return def;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        if (!Player.InCombat
            || Player.FindStatus((uint)ClassShared.SID.TrueNorth) != null
            || primaryTarget == null
            || primaryTarget is { Omnidirectional: true })
        {
            return;
        }

        // when enabled, RotationSolverReborn's live desired positional overrides the manual track selection
        var positional = _config.FollowRSRDesiredPositional ? Hints.RSRDesiredPositional : strategy.Option(Tracks.Positional).As<Positional>();
        if (positional == Positional.Any)
        {
            return;
        }

        //mainly from Basexan.UpdatePositionals
        var correct = positional switch
        {
            Positional.Flank => Math.Abs(primaryTarget.Rotation.ToDirection().Dot((Player.Position - primaryTarget.Position).Normalized())) < 0.7071067f,
            Positional.Rear => primaryTarget.Rotation.ToDirection().Dot((Player.Position - primaryTarget.Position).Normalized()) < -0.7071068f,
            _ => true
        };

        var cushion = strategy.Option(Tracks.EdgeBuffer).As<EdgeBufferStrategy>() switch
        {
            EdgeBufferStrategy.Small => 0.5f,
            EdgeBufferStrategy.Medium => 1.5f,
            EdgeBufferStrategy.Large => 3.0f,
            _ => 0f
        };

        Hints.RecommendedPositional = (primaryTarget, positional, true, correct);
        Hints.GoalZones.Add(Hints.GoalSingleTarget(primaryTarget, positional, Player, World.Actors, cushion: cushion));
    }
}
