using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class AutoTarget(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Track { General, Retarget, QuestBattle, DeepDungeon, EpicEcho, Hunt, FATE, TreasureHunt, Everything, CollectFATE, Treasure, MaxTargets, Zodiac, Foray }
    public enum GeneralStrategy { Aggressive, Passive }
    public enum RetargetStrategy { NoTarget, Hostiles, Always, Never }
    public enum Flag { Disabled, Enabled }

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition res = new("自动选敌", "根据不同条件自动选择目标并引怪。", "AI", "veyn", RotationModuleQuality.Basic, new(~0ul), 1000, 1, RotationModuleOrder.HighLevel, CanUseWhileRoleplaying: true, PvP: PvPCompatibility.Any);

        res.Define(Track.General).As<GeneralStrategy>("General", "常规")
            .AddOption(GeneralStrategy.Aggressive, "自动设置目标优先级", supportedTargets: ActionTargets.Hostile)
            .AddOption(GeneralStrategy.Passive, "什么都不做");

        res.Define(Track.Retarget).As<RetargetStrategy>("Retarget", "切换目标")
            .AddOption(RetargetStrategy.NoTarget, "仅在没有目标时切换")
            .AddOption(RetargetStrategy.Hostiles, "仅在未选中友方时切换")
            .AddOption(RetargetStrategy.Always, "始终切换到优先级最高的敌人")
            .AddOption(RetargetStrategy.Never, "不切换目标，仅调整敌人优先级");

        res.Define(Track.QuestBattle).As<Flag>("QuestBattle", "优先选择任务战斗中的首领", renderer: typeof(DefaultOffRenderer), uiPriority: -50)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.DeepDungeon).As<Flag>("DD", "优先选择深层迷宫的首领（仅限单人）", renderer: typeof(DefaultOffRenderer), uiPriority: -60)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.EpicEcho).As<Flag>("EE", "优先选择解除限制副本中的所有目标", renderer: typeof(DefaultOffRenderer), uiPriority: -70)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.Hunt).As<Flag>("Hunt", "优先选择已进入战斗的狩猎目标", renderer: typeof(DefaultOffRenderer), uiPriority: -80)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.FATE).As<Flag>("FATE", "优先选择当前临危受命中的敌人", renderer: typeof(DefaultOffRenderer), uiPriority: -90)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.TreasureHunt).As<Flag>("TreasureHunt", "优先选择寻宝副本中的敌人", renderer: typeof(DefaultOffRenderer), uiPriority: -100)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.Everything).As<Flag>("Everything", "将所有敌人列为优先目标", renderer: typeof(DefaultOffRenderer), uiPriority: -110)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.CollectFATE).As<Flag>("CollectFATE", "在上交物品类临危受命中忽略非主动攻击的敌人", renderer: typeof(DefaultOffRenderer), uiPriority: -120)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.Treasure).As<Flag>("Treasure", "打开宝箱", renderer: typeof(DefaultOffRenderer), uiPriority: -115)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.DefineInt(Track.MaxTargets, "最多引怪数量（0 表示不限）", minValue: 0, maxValue: 30, uiPriority: -130);

        res.Define(Track.Zodiac).As<Flag>("Zodiac", "优先选择当前黄道十二文书中的敌人", renderer: typeof(DefaultOffRenderer), uiPriority: -95)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);

        res.Define(Track.Foray).As<Flag>("Foray", "优先选择野外探索模块指定的目标（如博兹雅、新月岛）", renderer: typeof(DefaultOffRenderer), uiPriority: -105)
            .AddOption(Flag.Disabled)
            .AddOption(Flag.Enabled);
        return res;
    }

    // all targets closer than this many units to the player are considered to have the same priority
    // we use "is this the player's current target?" as a tiebreaker
    // due to the way goalzones work for jobs with weirdly shaped AOEs (cone, rect, etc), AI tends to move closer to a mob that isn't its primary target, and without a threshold, that results in switching target rapidly (sometimes every frame)
    public static float MinPriorityDistance(Actor player) => 3; // player.Role is Role.Tank or Role.Melee ? 3 : 25;

    record struct TargetKey(bool ShouldTarget, int Priority, float InvDistance, bool IsCurrentTarget) : IComparable<TargetKey>
    {
        public readonly int CompareTo(TargetKey other)
        {
            if (ShouldTarget.CompareTo(other.ShouldTarget) is var i && i != 0)
            {
                return i;
            }

            if (Math.Max(0, Priority).CompareTo(Math.Max(0, other.Priority)) is var j && j != 0)
            {
                return j;
            }

            if (InvDistance.CompareTo(other.InvDistance) is var k && k != 0)
            {
                return k;
            }

            return IsCurrentTarget.CompareTo(other.IsCurrentTarget);
        }

        public static TargetKey Create(AIHints.Enemy enemy, Actor player)
        {
            return new(enemy.ShouldBeTargeted, enemy.Priority, -Math.Max(MinPriorityDistance(player), player.DistanceToHitbox(enemy.Actor)), player.TargetID == enemy.Actor.InstanceID);
        }

        public static bool operator <(TargetKey left, TargetKey right) => left.CompareTo(right) < 0;
        public static bool operator <=(TargetKey left, TargetKey right) => left.CompareTo(right) <= 0;
        public static bool operator >(TargetKey left, TargetKey right) => left.CompareTo(right) > 0;
        public static bool operator >=(TargetKey left, TargetKey right) => left.CompareTo(right) >= 0;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        if (strategy.Option(Track.Treasure).As<Flag>() == Flag.Enabled)
        {
            Hints.InteractWithTarget ??= ClosestTreasure();
        }

        var generalOpt = strategy.Option(Track.General);
        var generalStrategy = generalOpt.As<GeneralStrategy>();
        if (generalStrategy == GeneralStrategy.Passive)
        {
            return;
        }

        var maxTargets = strategy.GetInt(Track.MaxTargets);
        var canPullMore = maxTargets == 0 || CountAggroed(maxTargets) < maxTargets;

        var currentTargetId = primaryTarget?.InstanceID ?? 0;

        Actor? bestTarget = null; // non-null if we bump any priorities
        var bestTargetKey = new TargetKey(false, 0, float.MinValue, false);
        void prioritize(AIHints.Enemy e, int prio)
        {
            e.Priority = prio;

            var key = TargetKey.Create(e, Player);
            if (key.CompareTo(bestTargetKey) > 0)
            {
                bestTarget = e.Actor;
                bestTargetKey = key;
            }
        }

        var allowAll = strategy.Option(Track.Everything).As<Flag>() == Flag.Enabled;

        if (strategy.Option(Track.QuestBattle).As<Flag>() == Flag.Enabled)
        {
            allowAll |= Bossmods.LoadedModules is [{ Info.Category: BossModuleInfo.Category.Quest }];
        }

        if (strategy.Option(Track.TreasureHunt).As<Flag>() == Flag.Enabled)
        {
            allowAll |= Bossmods.LoadedModules is [{ Info.Category: BossModuleInfo.Category.TreasureHunt }];
        }

        if (strategy.Option(Track.DeepDungeon).As<Flag>() == Flag.Enabled && World.Party.WithoutSlot(true, true, true).Length == 1)
        {
            allowAll |= Bossmods.LoadedModules is [{ Info.Category: BossModuleInfo.Category.DeepDungeon }];
        }

        if (strategy.Option(Track.EpicEcho).As<Flag>() == Flag.Enabled)
        {
            allowAll |= Utils.IsUnsynced(World, Player);
        }

        ulong huntTarget = 0;

        if (strategy.Option(Track.Hunt).As<Flag>() == Flag.Enabled && Bossmods.ActiveModule is
            {
                Info.Category: BossModuleInfo.Category.Hunt,
                PrimaryActor:
                {
                    HPRatio: <= 0.95f,
                    InstanceID: var i
                }
            }
        )
        {
            huntTarget = i;
        }

        var targetFates = strategy.Option(Track.FATE).As<Flag>() == Flag.Enabled && Utils.IsPlayerSyncedToFate(World);
        var targetFateMobs = World.Client.ActiveFate.Progress < 100;

        var turnin = Utils.GetFateItem(World.Client.ActiveFate.ID);
        if (turnin > 0)
        {
            if (strategy.Option(Track.CollectFATE).As<Flag>() == Flag.Enabled)
            {
                targetFateMobs = false;
            }
            else
            {
                // keep targeting mobs until we have enough turnin items (unless we are holding 10, in which case FateUtils is probably trying to perform turnin, let's not interrupt it)
                targetFateMobs |= World.Client.ActiveFate.HandInCount < FateUtils.TurnInGoldReq && World.Client.GetInventoryItemQuantity(turnin) < FateUtils.TurnInGoldReq;
            }
        }

        var targetZodiac = strategy.Option(Track.Zodiac).As<Flag>() == Flag.Enabled;

        var targetForay = strategy.Option(Track.Foray).As<Flag>() == Flag.Enabled && Bossmods.ActiveModule is
        {
            Info.Category: BossModuleInfo.Category.Foray
        };
        var forayPrimaryActor = targetForay ? Bossmods.ActiveModule!.PrimaryActor.OID : default;

        // first deal with pulling new enemies
        foreach (var target in Hints.PotentialTargets)
        {
            if (target.Actor.InstanceID == huntTarget)
            {
                prioritize(target, 0);
                continue;
            }

            if (canPullMore && allowAll && !target.Actor.IsStrikingDummy && target.Priority == AIHints.Enemy.PriorityUndesirable)
            {
                prioritize(target, 0);
                continue;
            }

            if (targetFates && target.Actor.FateID == World.Client.ActiveFate.ID)
            {
                if (target.Actor.NameID is 6737u or 6738u)
                {
                    prioritize(target, 1);
                    continue;
                }
                if (targetFateMobs && canPullMore)
                {
                    prioritize(target, 0);
                    continue;
                }
            }

            if (targetZodiac && IsRelicTarget(target.Actor))
            {
                prioritize(target, 0);
                continue;
            }

            if (targetForay && forayPrimaryActor != default && target.Actor.OID == forayPrimaryActor)
            {
                prioritize(target, 0);
                continue;
            }

            // add all other targets to potential targets list (e.g. if modules modify out-of-combat mob priority)
            if (target.Priority >= 0 || target.ShouldBeTargeted)
            {
                prioritize(target, target.Priority);
            }
        }

        // prioritizer yielded no results meaning there are no targets to pick, do nothing
        if (bestTarget == null)
        {
            return;
        }

        Hints.PotentialTargets.Sort(static (b, a) => a.Priority.CompareTo(b.Priority));
        Hints.HighestPotentialTargetPriority = Math.Max(0, Hints.PotentialTargets[0].Priority);

        var retargetStrategy = strategy.Option(Track.Retarget).As<RetargetStrategy>();
        if (retargetStrategy == RetargetStrategy.Never)
        {
            return;
        }

        var currentTarget = World.Actors.Find(Player.TargetID);

        var changeTarget = retargetStrategy switch
        {
            RetargetStrategy.Hostiles => currentTarget == null || !currentTarget.IsAlly,
            RetargetStrategy.NoTarget => currentTarget == null,
            _ => true
        };

        // if we have target to switch to, do that
        if (changeTarget)
        {
            Hints.SetForcedTarget(bestTarget, HintSource.Preset);
            primaryTarget = Hints.ForcedTarget;
        }
    }

    private Actor? ClosestTreasure()
    {
        Actor? closest = null;
        var minDistSq = float.MaxValue;
        var origin = Player.Position;
        foreach (var a in World.Actors)
        {
            if (a.Type != ActorType.Treasure || !a.IsTargetable || a.IsOpenTreasure)
            {
                continue;
            }
            var distSq = (a.Position - origin).LengthSq();
            if (distSq < minDistSq)
            {
                minDistSq = distSq;
                closest = a;
            }
        }
        return closest;
    }

    private int CountAggroed(long limit)
    {
        var count = 0;
        foreach (var a in World.Actors)
        {
            if (a.AggroPlayer && !a.IsDead && ++count >= limit)
            {
                break;
            }
        }
        return count;
    }

    // TODO: this shouldn't be here
    private unsafe bool IsRelicTarget(Actor a)
    {
        if (a.SpawnIndex < 0)
        {
            return false;
        }

        // leve targets xDDDD
        var obj = GameObjectManager.Instance()->Objects.IndexSorted[a.SpawnIndex];
        if (obj != null && obj.Value->NamePlateIconId == 71244)
        {
            return true;
        }

        var mgr = FFXIVClientStructs.FFXIV.Client.Game.UI.RelicNote.Instance();
        if (Service.LuminaRow<Lumina.Excel.Sheets.RelicNote>(mgr->RelicNoteId) is not { } book)
        {
            return false;
        }

        if (book.Fate[0].RowId == 0)
        {
            return false;
        }

        var i = 0;
        foreach (var mon in book.MonsterNoteTargetCommon)
        {
            var monster = mon.Value;
            if (mgr->GetMonsterProgress(i) < 3 && a.NameID == monster.BNpcName.RowId)
            {
                return true;
            }

            i++;
        }

        return false;
    }
}
