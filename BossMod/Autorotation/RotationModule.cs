namespace BossMod.Autorotation;

public enum RotationModuleQuality
{
    [PropertyDisplay("开发中 - 预期会出现很多问题（或直接无法使用）")]
    WIP,

    [PropertyDisplay("基础 - 预期标准循环可以工作，但仅此而已 - 适合升级或休闲内容，预期绿色/蓝色日志")]
    Basic,

    [PropertyDisplay("良好 - 预期在大多数情况下执行合理的动作，从死亡中恢复，有基本的规划支持 - 适合零式，预期蓝色/紫色日志")]
    Ok,

    [PropertyDisplay("优秀 - 预期在大多数情况下执行最优动作，规划器应覆盖剩余情况 - 适合所有内容，预期紫色/橙色日志")]
    Good,

    [PropertyDisplay("卓越 - 如果正确使用规划器，预期能够持续获得橙色/粉色日志")]
    Excellent,

    Count
}

public enum RotationModuleOrder
{
    [PropertyDisplay("[1] 高级策略模块。负责目标选择和敌人优先级。")]
    HighLevel = 1,

    [PropertyDisplay("[2] 标准循环/实用模块。负责决定使用哪些动作并设置目标区域。")]
    Actions = 2,

    [PropertyDisplay("[3] 移动模块。负责路径查找和执行移动。")]
    Movement = 3,
}

public enum PvPCompatibility
{
    None,
    PvPOnly,
    Any
}

// the configuration part of the rotation module
// importantly, it defines constraints (supported classes and level ranges) and strategy configs (with their sets of possible options) used by the module to make its decisions
// rotation modules can optionally be constrained to a specific boss module, if they are used to implement custom encounter-specific logic - these would only be available in plans for that module
public sealed record class RotationModuleDefinition(string DisplayName, string Description, string Category, string Author, RotationModuleQuality Quality, BitMask Classes, int MaxLevel, int MinLevel = 1, RotationModuleOrder Order = RotationModuleOrder.Actions, Type? RelatedBossModule = null, bool CanUseWhileRoleplaying = false, PvPCompatibility PvP = PvPCompatibility.None, bool DevMode = false)
{
    public readonly BitMask Classes = Classes;
    public readonly List<StrategyConfig> Configs = [];

    // unfortunately, c# doesn't support partial type inference, and forcing user to spell out track enum twice is obnoxious, so here's the hopefully cheap solution
    public readonly ref struct DefineRef(List<StrategyConfig> configs, int index)
    {
        public ConfigRef<Selector> As<Selector>(string internalName, string displayName = "", float uiPriority = 0, Type? renderer = null) where Selector : Enum
        {
            if (configs.Count != index)
                throw new ArgumentException($"Unexpected index for {internalName}: expected {index}, cur size {configs.Count}");
            var config = new StrategyConfigTrack(typeof(Selector), internalName, displayName, uiPriority, renderer ?? typeof(TrackRenderer));
            configs.Add(config);
            return new(config);
        }
    }

    public readonly ref struct ConfigRef<Index>(StrategyConfigTrack config) where Index : Enum
    {
        public ConfigRef<Index> AddOption(Index expectedIndex, string displayName = "", float cooldown = 0, float effect = 0, ActionTargets supportedTargets = ActionTargets.None, int minLevel = 1, int maxLevel = int.MaxValue, float defaultPriority = ActionQueue.Priority.Medium, string? internalNameOverride = null)
        {
            var idx = (int)(object)expectedIndex;
            var internalName = internalNameOverride ?? expectedIndex.ToString();
            if (config.Options.Count != idx)
                throw new ArgumentException($"Unexpected index value for {internalName}: expected {expectedIndex} ({idx}), got {config.Options.Count}");
            config.Options.Add(new(internalName, displayName)
            {
                Cooldown = cooldown,
                Effect = effect,
                SupportedTargets = supportedTargets,
                MinLevel = minLevel,
                MaxLevel = maxLevel,
                DefaultPriority = defaultPriority,
            });
            return this;
        }

        public ConfigRef<Index> AddAssociatedAction(ActionID aid)
        {
            config.AssociatedActions.Add(aid);
            return this;
        }

        public ConfigRef<Index> AddAssociatedActions<AID>(params AID[] aids) where AID : Enum
        {
            foreach (var aid in aids)
                config.AssociatedActions.Add(ActionID.MakeSpell(aid));
            return this;
        }

        public ConfigRef<Index> VisibleWhen<TrackIndex>(TrackIndex track, int option) where TrackIndex : Enum
        {
            config.VisibleWhenTrack = (int)(object)track;
            config.VisibleWhenOption = option;
            return this;
        }
    }

    public DefineRef Define<Index>(Index expectedIndex) where Index : Enum => new(Configs, (int)(object)expectedIndex);

    public void DefineFloat<Index>(Index expectedIndex, string displayName = "", float minValue = 0, float maxValue = float.MaxValue, float uiPriority = 0) where Index : Enum
    {
        var idx = (int)(object)expectedIndex;
        var internalName = expectedIndex.ToString();
        if (Configs.Count != idx)
            throw new ArgumentException($"Unexpected index value for {internalName}: expected {idx}, cur size {Configs.Count}");
        Configs.Add(new StrategyConfigFloat(internalName, displayName, minValue, maxValue, uiPriority, typeof(FloatRenderer)));
    }

    public void DefineInt<Index>(Index expectedIndex, string displayName = "", long minValue = 0, long maxValue = long.MaxValue, float uiPriority = 0) where Index : Enum
    {
        var idx = (int)(object)expectedIndex;
        var internalName = expectedIndex.ToString();
        if (Configs.Count != idx)
            throw new ArgumentException($"Unexpected index value for {internalName}: expected {idx}, cur size {Configs.Count}");
        Configs.Add(new StrategyConfigInt(internalName, displayName, minValue, maxValue, uiPriority, typeof(IntRenderer)));
    }

    internal T NonDefault<T>(params T[] args) where T : struct
    {
        T last = default;
        foreach (var arg in args)
        {
            if (!EqualityComparer<T>.Default.Equals(arg, default))
                return arg;
            last = arg;
        }

        return last;
    }

    public RotationModuleDefinition WithStrategies<S>() where S : struct
    {
        GeneratedStrategies.AddStrategies<S>(this);
        return this;
    }
}

// base class for rotation modules
// each rotation module should contain a `public static RotationModuleDefinition Definition()` function
public abstract class RotationModule(RotationModuleManager manager, Actor player) : IDisposable
{
    public readonly RotationModuleManager Manager = manager;
    public readonly Actor Player = player;
    public BossModuleManager Bossmods => Manager.Bossmods;
    public WorldState World => Manager.Bossmods.WorldState;
    public AIHints Hints => Manager.Hints;
    public virtual void Dispose()
    {
        GC.SuppressFinalize(this);
    }

    // the main entry point of the module - given a set of strategy values, fill the queue with a set of actions to execute
    public abstract void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving);

    public virtual bool WantsLoSFix => false;

    public virtual string DescribeState() => "";

    // utility to check action/trait unlocks
    public bool ActionUnlocked(ActionID action) => ActionDefinitions.Instance[action]?.IsUnlocked(World, Player) ?? false;

    public bool ActionUnlocked<AID>(AID aid) where AID : Enum => ActionUnlocked(ActionID.MakeSpell(aid));

    private static readonly Dictionary<uint, (byte Level, uint QuestRowId)> _traitCache = [];

    public AID BestActionUnlocked<AID>(params ReadOnlySpan<AID> aids) where AID : struct, Enum
    {
        var len = aids.Length;
        for (var i = 0; i < len; ++i)
        {
            var aid = aids[i];
            if (ActionUnlocked(aid))
            {
                return aid;
            }
        }
        return default;
    }

    public float MaxChargesIn(ActionID action)
    {
        if (ActionDefinitions.Instance[action] is not { } def || !def.IsUnlocked(World, Player))
            return float.MaxValue;

        return def.ChargeCapIn(World.Client.Cooldowns, World.Client.DutyActions, Player.Level);
    }

    public float MaxChargesIn<AID>(AID aid) where AID : Enum => MaxChargesIn(ActionID.MakeSpell(aid));

    public bool TraitUnlocked(uint id)
    {
        if (!_traitCache.TryGetValue(id, out var info))
        {
            var trait = Service.LuminaRow<Lumina.Excel.Sheets.Trait>(id);
            info = (trait?.Level ?? 0, trait?.Quest.RowId ?? 0);
            _traitCache[id] = info;
        }
        return Player.Level >= info.Level && (ActionDefinitions.Instance.UnlockCheck?.Invoke(info.QuestRowId) ?? true);
    }

    // utility to resolve the target overrides; returns null on failure - in this case module is expected to run smart-targeting logic
    // expected usage is `ResolveTargetOverride(strategy) ?? CustomSmartTargetingLogic(...)`
    protected Actor? ResolveTarget(in StrategyValueTrack strategy) => Manager.ResolveTargetOverride(strategy.Target, strategy.TargetParam);
    protected Actor? ResolveTarget<T>(in Track<T> track) where T : struct => ResolveTarget(track.TrackRaw);
    protected AIHints.Enemy? ResolveEnemy<T>(in Track<T> track) where T : struct => Hints.FindEnemy(ResolveTarget(track.TrackRaw));
    protected WPos ResolveTargetLocation(in StrategyValueTrack strategy) => Manager.ResolveTargetLocation(strategy.Target, strategy.TargetParam, strategy.Offset1, strategy.Offset2);

    protected float StatusDuration(DateTime expireAt) => Math.Max((float)(expireAt - World.CurrentTime).TotalSeconds, 0.0f);

    // this also checks pending statuses
    // note that we check pending statuses first - otherwise we get the same problem with double refresh if we try to refresh early (we find old status even though we have pending one)
    protected (float Left, int Stacks) StatusDetails(Actor? actor, uint sid, ulong sourceID, float pendingDuration = 1000)
    {
        var status = actor?.FindStatus(sid, sourceID, World.FutureTime(pendingDuration));
        return status != null ? (StatusDuration(status.Value.ExpireAt), status.Value.Extra & 0xFF) : (0, 0);
    }
    protected (float Left, int Stacks) StatusDetails<SID>(Actor? actor, SID sid, ulong sourceID, float pendingDuration = 1000) where SID : Enum => StatusDetails(actor, EnumCast.ToUInt32(sid), sourceID, pendingDuration);
    protected (float Left, int Stacks) StatusDetails<SID>(AIHints.Enemy? enemy, SID sid, ulong sourceID, float pendingDuration = 1000) where SID : Enum => StatusDetails(enemy?.Actor, EnumCast.ToUInt32(sid), sourceID, pendingDuration);
    protected (float Left, int Stacks) SelfStatusDetails(uint sid, float pendingDuration = 1000) => StatusDetails(Player, sid, Player.InstanceID, pendingDuration);
    protected (float Left, int Stacks) SelfStatusDetails<SID>(SID sid, float pendingDuration = 1000) where SID : Enum => StatusDetails(Player, sid, Player.InstanceID, pendingDuration);

    protected float SelfStatusLeft(uint sid, float pendingDuration = 1000) => SelfStatusDetails(sid, pendingDuration).Left;
    protected float SelfStatusLeft<SID>(SID sid, float pendingDuration = 1000) where SID : Enum => SelfStatusDetails(sid, pendingDuration).Left;
    protected float PotionStatusLeft() => SelfStatusLeft(49, 30);

    protected float GCD => World.Client.Cooldowns[ActionDefinitions.GCDGroup].Remaining; // 2.5 max (decreased by SkS), 0 if not on gcd
    protected float PotionCD => World.Client.Cooldowns[ActionDefinitions.PotionCDGroup].Remaining; // variable max

    // find a slot containing specified duty action; returns -1 if not found
    public int FindDutyActionSlot(ActionID action)
    {
        var dutyActions = World.Client.DutyActions;
        for (var i = 0; i < dutyActions.Length; ++i)
        {
            if (dutyActions[i].Action == action)
            {
                return i;
            }
        }
        return -1;
    }
    // find a slot containing specified duty action, if other duty action is the specified one; returns -1 if not found, or other action is different
    public int FindDutyActionSlot(ActionID action, ActionID other)
    {
        var slot = FindDutyActionSlot(action);
        return slot >= 0 && World.Client.DutyActions[1 - slot].Action == other ? slot : -1;
    }

    public int FindDutyActionSlot<AID>(AID aid) where AID : Enum => FindDutyActionSlot(ActionID.MakeSpell(aid));

    public float DutyActionCD(int slot) => slot is >= 0 and < 7
        ? (ActionDefinitions.Instance[World.Client.DutyActions[slot].Action]?.ReadyIn(World.Client.Cooldowns, World.Client.DutyActions) ?? float.MaxValue)
        : float.MaxValue;
    public float DutyActionCD(ActionID action) => DutyActionCD(FindDutyActionSlot(action));

    protected (float Left, float In) EstimateRaidBuffTimings(Actor? primaryTarget)
    {
        if (primaryTarget == null || !primaryTarget.IsStrikingDummy)
            return (Bossmods.RaidCooldowns.DamageBuffLeft(Player, primaryTarget), Bossmods.RaidCooldowns.NextDamageBuffIn());

        // hack for a dummy: expect that raidbuffs appear at 7.8s and then every 120s
        var cycleTime = (float)(Player.InCombat ? (World.CurrentTime - Manager.CombatStart).TotalSeconds : 0) - 7.8f;
        if (cycleTime < 0)
            return (0, 0); // very beginning of a fight

        cycleTime %= 120;
        return cycleTime < 20 ? (20 - cycleTime, 0) : (0, 120 - cycleTime);
    }

    protected (Actor? Target, P Priority) FindBetterTargetBy<P>(Actor? initial, float maxDistanceFromPlayer, Func<Actor, P> prioFunc, Func<AIHints.Enemy, bool>? filterFunc = null) where P : struct, IComparable
    {
        bool inRange(Actor tar) => tar.Position.InCircle(Player.Position, maxDistanceFromPlayer + tar.HitboxRadius + 0.5f);

        if (initial != null && !inRange(initial))
        {
            initial = null;
        }

        var bestTarget = initial;
        var bestPrio = initial != null ? prioFunc(initial) : default;
        var priorityTargets = Hints.PriorityTargetsSpan;
        var len = priorityTargets.Length;
        for (var i = 0; i < len; ++i)
        {
            var enemy = priorityTargets[i];
            if (enemy.Actor == initial || !inRange(enemy.Actor) || filterFunc != null && !filterFunc(enemy))
                continue;

            var newPrio = prioFunc(enemy.Actor);
            if (Comparer<P>.Default.Compare(newPrio, bestPrio) > 0)
            {
                bestPrio = newPrio;
                bestTarget = enemy.Actor;
            }
        }
        return (bestTarget, bestPrio);
    }
}

public abstract class TypedRotationModule<TValues>(RotationModuleManager manager, Actor player) : RotationModule(manager, player) where TValues : struct
{
    public abstract void Execute(in TValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving);

    public sealed override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving) => Execute(ValueConverter.FromValues<TValues>(strategy), primaryTarget, estimatedAnimLockDelay, isMoving);
}
