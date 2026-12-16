namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class NormalMovement(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Track { Destination, Range, Cast, SpecialModes, ForbiddenZoneCushion, DelayMovement, SeparateDodgeDelay, DodgeDelayMovement }
    public enum DestinationStrategy { None, Pathfind, Explicit }
    public enum RangeStrategy { Any, MaxRange, GreedGCDExplicit, GreedLastMomentExplicit, GreedAutomatic, Drag }
    public enum CastStrategy { Leeway, Explicit, Greedy, FinishMove, DropMove, FinishInstants, DropInstants }
    public enum ForbiddenZoneCushionStrategy { None, Small, Medium, Large }
    public enum SpecialModesStrategy { Automatic, Ignore }
    public enum DelayMovementStrategy { None, Short, Long }
    public enum SeparateDodgeDelayStrategy { Disabled, Enabled }

    public const float GreedTolerance = 0.15f;
    public const float MeleeRange = 2.6f;
    public const float CasterRange = 25f;

    public static RotationModuleDefinition Definition()
    {
        var res = new RotationModuleDefinition("自动移动", "根据寻路结果或指定坐标自动移动角色。", "AI", "veyn", RotationModuleQuality.Good, new(~0ul), 1000, 1, RotationModuleOrder.Movement, CanUseWhileRoleplaying: true, PvP: PvPCompatibility.Any);
        res.Define(Track.Destination).As<DestinationStrategy>("Destination", "目的地", 30)
            .AddOption(DestinationStrategy.None, "不自动移动")
            .AddOption(DestinationStrategy.Pathfind, "使用标准寻路寻找最佳位置")
            .AddOption(DestinationStrategy.Explicit, "移动到指定位置", supportedTargets: ActionTargets.Area);

        // note that these options used to be melee-specific - internal names are kept unchanged for convenience
        res.Define(Track.Range).As<RangeStrategy>("Range", "距离", 20)
            .AddOption(RangeStrategy.Any, "直接前往目的地")
            .AddOption(RangeStrategy.MaxRange, "在能攻击到目标的范围内尽量靠近目的地", supportedTargets: ActionTargets.Hostile)
            .AddOption(RangeStrategy.GreedGCDExplicit, "保持在攻击范围内直到最后一个 GCD，确保在计划条目结束前到达目的地", supportedTargets: ActionTargets.Hostile)
            .AddOption(RangeStrategy.GreedLastMomentExplicit, "保持在攻击范围内直到最后一刻，确保在计划条目结束前到达目的地", supportedTargets: ActionTargets.Hostile)
            .AddOption(RangeStrategy.GreedAutomatic, "尽量保持在攻击范围内，并争取在机制判定前到达安全区域", supportedTargets: ActionTargets.Hostile)
            .AddOption(RangeStrategy.Drag, "拉动目标", supportedTargets: ActionTargets.Hostile);

        res.Define(Track.Cast).As<CastStrategy>("Cast", "咏唱", 10)
            .AddOption(CastStrategy.Leeway, "只要来得及到达安全区域，就继续滑步咏唱")
            .AddOption(CastStrategy.Explicit, "只要能在计划条目结束前到达目的地，就继续滑步咏唱")
            .AddOption(CastStrategy.Greedy, "即使可能被范围攻击命中也不中断咏唱")
            .AddOption(CastStrategy.FinishMove, "当前咏唱结束后立即移动，到达目的地前只用瞬发技能")
            .AddOption(CastStrategy.DropMove, "尽快移动，必要时中断咏唱，到达目的地前只用瞬发技能")
            .AddOption(CastStrategy.FinishInstants, "当前咏唱结束后不再咏唱")
            .AddOption(CastStrategy.DropInstants, "不使用咏唱技能，必要时中断当前咏唱");
        res.Define(Track.SpecialModes).As<SpecialModesStrategy>("SpecialModes", "特殊机制", -1)
            .AddOption(SpecialModesStrategy.Automatic, "自动处理击退、热病等特殊机制")
            .AddOption(SpecialModesStrategy.Ignore, "忽略击退、热病等特殊机制");
        res.Define(Track.ForbiddenZoneCushion).As<ForbiddenZoneCushionStrategy>("ForbiddenZoneCushion", "躲避余量", 25)
            .AddOption(ForbiddenZoneCushionStrategy.None, "寻路时不预留安全距离")
            .AddOption(ForbiddenZoneCushionStrategy.Small, "尽量与危险区域保持 0.5 米距离")
            .AddOption(ForbiddenZoneCushionStrategy.Medium, "尽量与危险区域保持 1.5 米距离")
            .AddOption(ForbiddenZoneCushionStrategy.Large, "尽量与危险区域保持 3 米距离");
        res.Define(Track.DelayMovement).As<DelayMovementStrategy>("DelayMovement", "移动延迟", 9)
            .AddOption(DelayMovementStrategy.None, "立即移动")
            .AddOption(DelayMovementStrategy.Short, "延迟 0.5 秒移动")
            .AddOption(DelayMovementStrategy.Long, "延迟 1 秒移动");
        res.Define(Track.SeparateDodgeDelay).As<SeparateDodgeDelayStrategy>("SeparateDodgeDelay", "单独设置躲避延迟", 8, renderer: typeof(DefaultOffRenderer))
            .AddOption(SeparateDodgeDelayStrategy.Disabled, "禁用")
            .AddOption(SeparateDodgeDelayStrategy.Enabled, "启用");
        res.Define(Track.DodgeDelayMovement).As<DelayMovementStrategy>("DodgeDelayMovement", "躲避延迟", 7)
            .AddOption(DelayMovementStrategy.None, "立即躲避")
            .AddOption(DelayMovementStrategy.Short, "延迟 0.5 秒躲避")
            .AddOption(DelayMovementStrategy.Long, "延迟 1 秒躲避")
            .VisibleWhen(Track.SeparateDodgeDelay, (int)SeparateDodgeDelayStrategy.Enabled);
        return res;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving) { }
}
