namespace BossMod.Dawntrail.Ultimate.FRU;

// TODO: can target change if boss is provoked mid cast?
sealed class P4AkhMorn(BossModule module) : Components.UniformStackSpread(module, 4f, default, 4)
{
    public int NumCasts;
    private readonly FRUConfig _config = Service.Config.Get<FRUConfig>();

    public override void AddHints(int slot, Actor actor, TextHints hints)
    {
        base.AddHints(slot, actor, hints);
        if (!_config.UseNAUR || Stacks.Count == 0)
        {
            return;
        }

        var assignment = FRUNaur.Assignment(Module, slot);
        if (assignment == PartyRolesConfig.Assignment.Unassigned)
        {
            return;
        }

        var tank = actor.Role == Role.Tank;
        hints.Add(_config.NAURAkhMornStrategy switch
        {
            FRUConfig.NAURAkhMorn.LightParties => $"NAUR：去{(FRUNaur.IsGroup1(assignment) ? "北" : "南")}侧小队分摊",
            FRUConfig.NAURAkhMorn.TanksTogether => tank ? "NAUR：6-2，远离大团与另一名坦克分摊" : "NAUR：6-2，大团中央分摊",
            FRUConfig.NAURAkhMorn.TanksSolo => tank ? "NAUR：远离大团和另一名坦克，单吃死亡轮回" : "NAUR：大团中央分摊，远离双坦",
            _ => tank ? "NAUR：7-1，指定坦克单吃死亡轮回，另一名坦克与大团在中央分摊（时间结晶后互换）" : "NAUR：7-1，大团中央分摊"
        }, false);
    }

    public override void DrawArenaForeground(int pcSlot, Actor pc)
    {
        base.DrawArenaForeground(pcSlot, pc);
        var assignment = FRUNaur.Assignment(Module, pcSlot);
        if (!_config.UseNAUR || Stacks.Count == 0 || assignment == PartyRolesConfig.Assignment.Unassigned)
        {
            return;
        }

        if (_config.NAURAkhMornStrategy == FRUConfig.NAURAkhMorn.LightParties)
        {
            FRUNaur.DrawSpot(Arena, Arena.Center + new WDir(default, FRUNaur.IsGroup1(assignment) ? -6f : 6f));
        }
        else if (pc.Role != Role.Tank)
        {
            FRUNaur.DrawSpot(Arena, Arena.Center);
        }
    }

    public override void OnCastStarted(Actor caster, ActorCastInfo spell)
    {
        if (spell.Action.ID is (uint)AID.AkhMornOracle or (uint)AID.AkhMornUsurper && WorldState.Actors.Find(caster.TargetID) is var target && target != null)
        {
            AddStack(target, Module.CastFinishAt(spell, 0.9d));
        }
    }

    public override void OnEventCast(Actor caster, ActorCastEvent spell)
    {
        if (spell.Action.ID == (uint)AID.AkhMornAOEOracle)
        {
            ++NumCasts;
        }
    }
}
