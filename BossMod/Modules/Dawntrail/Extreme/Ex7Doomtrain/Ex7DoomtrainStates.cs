namespace BossMod.Dawntrail.Extreme.Ex7Doomtrain;

sealed class Ex7DoomtrainStates : StateMachineBuilder
{
    public Ex7DoomtrainStates(BossModule module) : base(module)
    {
        var aether = Module.Enemies((uint)OID.Aether);
        SimplePhase(default, Phase1, "车厢 1-3 + 转场")
            .ActivateOnEnter<ArenaChanges>()
            .Raw.Update = () =>
            {
                var count = aether.Count;
                for (var i = 0; i < count; ++i)
                {
                    if (aether[i].IsDead)
                    {
                        return true;
                    }
                }
                return false;
            };
        DeathPhase(1u, Phase2)
            .ActivateOnEnter<Launchpad>();
    }

    private void Phase1(uint id)
    {
        Car1(id, 8.2f);
        Car2(id + 0x10000u, 2.2f);
        Car3p1(id + 0x20000u, 5.8f);
        Intermission(id + 0x30000u, 101.5f);
    }

    private void Phase2(uint id)
    {
        ComponentCondition<RunawayTrain>(id, 4.3f, static comp => comp.Activation != default)
            .ActivateOnEnter<RunawayTrain>()
            .SetHint(StateMachine.StateHint.DowntimeStart);
        ComponentCondition<RunawayTrain>(id + 1u, 15.2f, static comp => comp.NumCasts != 0, "全屏攻击")
            .DeactivateOnExit<RunawayTrain>()
            .ExecOnExit<ArenaChanges>(static comp => comp.SetCar(3u)) // restore arena bounds
            .SetHint(StateMachine.StateHint.Raidwide);
        Car3p2(id + 0x10u, 5.1f);
        Car4(id + 0x10000u, 5.2f);
    }

    private void Car1(uint id, float delay)
    {
        CastMulti(id, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], delay, 4f, "判定分散或分摊")
            .ActivateOnEnter<DeadMansOverdraught>();
        ComponentCondition<DeadMansExpress>(id + 0x10u, 8.1f, static comp => comp.NumCasts != 0, "击退")
            .ActivateOnEnter<PlasmaBeam>()
            .ActivateOnEnter<DeadMansExpress>()
            .DeactivateOnExit<DeadMansExpress>()
            .ExecOnExit<DeadMansOverdraught>(static comp => comp.AddStackSpread(5.1d))
            .SetHint(StateMachine.StateHint.Knockback);
        ComponentCondition<PlasmaBeam>(id + 0x20u, 2f, static comp => comp.NumCasts != 0, "直线范围攻击")
            .DeactivateOnExit<PlasmaBeam>();
        ComponentCondition<DeadMansOverdraught>(id + 0x30u, 3.1f, static comp => comp.Counter == 1u, "分散/分摊结算");
        CastMulti(id + 0x40u, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], 2f, 4f, "判定分散或分摊");
        ComponentCondition<DeadMansWindpipe>(id + 0x50u, 8.1f, static comp => comp.NumCasts != 0, "吸引")
            .ActivateOnEnter<DeadMansBlastpipe>()
            .ExecOnEnter<DeadMansOverdraught>(static comp => comp.AddStackSpread(5.1d))
            .ActivateOnEnter<DeadMansWindpipe>()
            .DeactivateOnExit<DeadMansWindpipe>()
            .SetHint(StateMachine.StateHint.Knockback);
        ComponentCondition<DeadMansBlastpipe>(id + 0x60u, 2f, static comp => comp.NumCasts != 0, "矩形范围攻击")
            .DeactivateOnExit<DeadMansBlastpipe>();
        ComponentCondition<DeadMansOverdraught>(id + 0x70u, 2.1f, static comp => comp.Counter == 2u, "分散/分摊结算")
            .DeactivateOnExit<DeadMansOverdraught>();
        ComponentCondition<UnlimitedExpress>(id + 0x80u, 7.8f, static comp => comp.NumCasts != 0, "全屏攻击")
            .ActivateOnEnter<UnlimitedExpress>()
            .DeactivateOnExit<UnlimitedExpress>()
            .SetHint(StateMachine.StateHint.Raidwide);
        Targetable(id + 0x90u, false, 0.2f, "首领不可选中")
            .SetHint(StateMachine.StateHint.DowntimeStart);
        Targetable(id + 0xA0u, true, 5.8f, "首领可选中")
            .SetHint(StateMachine.StateHint.DowntimeEnd);
    }

    private void Car2(uint id, float delay)
    {
        CastMulti(id, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], delay, 4f, "第 1 次判定分散或分摊")
            .ActivateOnEnter<DeadMansOverdraught>();
        ComponentCondition<ElectrayLong>(id + 0x10u, 14.3f, static comp => comp.NumCasts != 0, "第 1 轮直线范围攻击")
            .ActivateOnEnter<ElectrayShort>()
            .ActivateOnEnter<ElectrayMedium>()
            .ActivateOnEnter<ElectrayLong>()
            .ActivateOnEnter<PlasmaBeam>()
            .ActivateOnEnter<DeadMansBlastpipe>()
            .ActivateOnEnter<DeadMansWindpipe>()
            .ActivateOnEnter<DeadMansExpress>()
            .ExecOnExit<ElectrayLong>(static comp => comp.NumCasts = 0)
            .ExecOnExit<DeadMansOverdraught>(static comp => comp.AddStackSpread(5.9d));
        ComponentCondition<DeadMansOverdraught>(id + 0x20u, 5.9f, static comp => comp.Counter == 1u, "第 1 次分散/分摊结算");
        CastMulti(id + 0x40u, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], 2f, 4f, "第 2 次判定分散或分摊")
            .ActivateOnExit<LightningBurst>();
        ComponentCondition<ElectrayLong>(id + 0x30u, 4.6f, static comp => comp.NumCasts != 0, "第 2 轮直线范围攻击")
            .ExecOnExit<ElectrayLong>(static comp => comp.NumCasts = 0);
        ComponentCondition<LightningBurst>(id + 040u, 2.6f, static comp => comp.NumCasts != 0, "死刑")
            .DeactivateOnExit<LightningBurst>();
        ComponentCondition<ElectrayLong>(id + 0x50u, 8.7f, static comp => comp.NumCasts != 0, "第 3 轮直线范围攻击")
            .DeactivateOnExit<ElectrayShort>()
            .DeactivateOnExit<ElectrayMedium>()
            .DeactivateOnExit<ElectrayLong>()
            .ExecOnExit<DeadMansOverdraught>(static comp => comp.AddStackSpread(5.9d));
        ComponentCondition<DeadMansOverdraught>(id + 0x60u, 5.9f, static comp => comp.Counter == 2u, "第 2 次分散/分摊结算")
            .DeactivateOnExit<DeadMansBlastpipe>()
            .DeactivateOnExit<DeadMansWindpipe>()
            .DeactivateOnExit<DeadMansExpress>()
            .DeactivateOnExit<PlasmaBeam>()
            .DeactivateOnExit<DeadMansOverdraught>();
        ComponentCondition<UnlimitedExpress>(id + 0x70u, 7.8f, static comp => comp.NumCasts != 0, "全屏攻击")
            .ActivateOnEnter<UnlimitedExpress>()
            .DeactivateOnExit<UnlimitedExpress>()
            .SetHint(StateMachine.StateHint.Raidwide);
        Targetable(id + 0x90u, false, 0.2f, "首领不可选中")
            .SetHint(StateMachine.StateHint.DowntimeStart);
    }

    private void Car3p1(uint id, float delay)
    {
        Targetable(id, true, delay, "首领可选中")
            .ActivateOnEnter<LightningBurst>()
            .SetHint(StateMachine.StateHint.DowntimeEnd);
        ComponentCondition<LightningBurst>(id + 0x10u, 9.6f, static comp => comp.NumCasts != 0, "死刑")
            .DeactivateOnExit<LightningBurst>()
            .SetHint(StateMachine.StateHint.Tankbuster);
        Cast(id + 0x20u, AID.RunawayTrainVisual1, 7.7f, 5f, "失控列车转场");
        Targetable(id + 0x30u, false, 3.7f, "首领不可选中")
            .SetHint(StateMachine.StateHint.DowntimeStart);
    }

    private void Intermission(uint id, float delay)
    {
        Timeout(id + 0x10u, delay, "光球狂暴")
            .ActivateOnEnter<AetherocharAetherosote>()
            .ActivateOnEnter<AetherialRay>();
    }

    private void Car3p2(uint id, float delay)
    {
        Timeout(id, delay, "首领重新出现")
            .ActivateOnEnter<Shockwave>()
            .SetHint(StateMachine.StateHint.DowntimeEnd);
        ComponentCondition<Shockwave>(id + 0x10u, 14.2f, static comp => comp.NumCasts != 0, "全屏攻击")
            .ActivateOnEnter<LightningBurst>()
            .DeactivateOnExit<Shockwave>()
            .SetHint(StateMachine.StateHint.Raidwide);
        Tankbusters(id + 0x20u, 9.9f, false);
        TowersAndDerail(id + 0x30u, 8.6f, 2.9f, 3, 5.2f);
    }

    private void Car4(uint id, float delay)
    {
        ComponentCondition<ZoomCounter>(id, delay, static comp => comp.NumCasts != 0)
            .ActivateOnEnter<ZoomCounter>()
            .DeactivateOnExit<ZoomCounter>();
        ThirdRail(id + 0x10u, 10.1f);
        HeadlightBreath(id + 0x20u, 10.2f);
        Cast(id + 0x100u, AID.ArcaneRevelation, 3.5f, 2f, "奥秘启示开始")
            .ActivateOnEnter<HailOfThunder>()
            .ActivateOnEnter<DesignatedConductor>();
        ComponentCondition<HailOfThunder>(id + 0x110u, 39.8f, static comp => comp.NumCasts >= 3, "奥秘启示结束")
            .DeactivateOnExit<HailOfThunder>()
            .DeactivateOnExit<DesignatedConductor>();
        HeadlightBreath(id + 0x200u, 12.8f);

        Dictionary<AID, (uint seqID, Action<uint> buildState)> fork = new()
        {
            [AID.LightningBurstVisual] = ((id >> 24) + 1u, Car4End),
            [AID.DerailmentSiegeVisual2] = ((id >> 24) + 2u, Car4EndShort)
        };
        CastStartFork(id + 0x210u, fork, 9.3f, "地面圈或踩塔")
            .ActivateOnEnter<LightningBurst>()
            .ActivateOnEnter<ThirdRailBait>()
            .ActivateOnEnter<ThirdRail>()
            .ActivateOnEnter<DerailmentSiege>()
            .DeactivateOnExit<ThirdRailBait>()
            .DeactivateOnExit<ThirdRail>();
    }

    private void Car4End(uint id)
    {
        Tankbusters(id, 5.6f, false);
        TowersAndDerail(id + 0x10u, 10.7f, 3.9f, 4, 6.2f, false);
        Car5(id + 0x20000u, 18.3f);
        Car6(id + 0x30000u, 5.2f);
    }

    private void Car4EndShort(uint id)
    {
        TowersAndDerail(id + 0x10u, 7.1f, 3.9f, 4, 6.2f, false, true);
        Car5(id + 0x20000u, 18.3f);
        Car6(id + 0x30000u, 5.2f);
    }

    private void Car5(uint id, float delay)
    {
        ComponentCondition<Plummet>(id, delay, static comp => comp.NumWaves >= 1, "第 1 次分散")
            .ActivateOnEnter<Plummet>();
        ThirdRail(id + 0x10u, 5f);
        ComponentCondition<Plummet>(id + 0x20u, 10.1f, static comp => comp.NumWaves >= 2, "第 2 次分散");
        Tankbusters(id + 0x30u, 6.6f);
        ComponentCondition<Plummet>(id + 0x40u, 9.6f, static comp => comp.NumWaves >= 3, "第 3 次分散")
            .DeactivateOnExit<Plummet>();
        ThirdRail(id + 0x50u, 5f);
        TowersAndDerail(id + 0x60u, 12.3f, 4.9f, 5, 5.6f);
    }

    private void Car6(uint id, float delay)
    {
        ComponentCondition<ZoomCounter>(id, delay, static comp => comp.NumCasts != 0)
            .ActivateOnEnter<ZoomCounter>()
            .ActivateOnEnter<DeadMansOverdraught>()
            .ExecOnEnter<DeadMansOverdraught>(static comp => comp.AutoActivate = true)
            .ActivateOnEnter<PlasmaBeam>()
            .DeactivateOnExit<ZoomCounter>();
        CastMulti(id + 0x2u, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], 5.1f, 4f, "第 1 次判定分散或分摊");
        Cast(id + 0x10u, AID.TurretCrossing, 2.1f, 3f)
            .ActivateOnEnter<ElectrayShort>()
            .ActivateOnEnter<ElectrayMedium>()
            .ActivateOnEnter<ElectrayLong>()
            .ActivateOnEnter<Breathlight>()
            .ExecOnEnter<Breathlight>(static comp => comp.Draw = false);
        Lasers(id + 0x20u, 9.2f, "第 1 轮激光")
            .ExecOnExit<Breathlight>(static comp => comp.Draw = true);
        HeadlightBreath(id + 0x21u, 4f, false);
        Lasers(id + 0x30u, 9.5f, "第 2 轮激光 + 木箱消失")
            .ActivateOnEnter<Plummet>();
        ComponentCondition<Plummet>(id + 0x40u, 3.8f, static comp => comp.NumWaves != 0, "分散")
            .DeactivateOnExit<Plummet>();
        ThirdRail(id + 0x50u, 5f);
        Lasers(id + 0x60u, 8.3f, "第 3 轮激光")
            .ActivateOnEnter<DeadMansBlastpipe>()
            .ActivateOnEnter<DeadMansWindpipe>()
            .ActivateOnEnter<DeadMansExpress>();
        ComponentCondition<DeadMansOverdraught>(id + 0x62u, 6.9f, static comp => comp.Counter >= 1u, "第 1 次分散/分摊结算", 100f);
        Tankbusters(id + 0x70u, 7.5f);
        CastMulti(id + 0x80u, [AID.DeadMansOverdraughtSpread, AID.DeadMansOverdraughtStack], 3.5f, 4f, "第 2 次判定分散或分摊");
        Cast(id + 0x100u, AID.ArcaneRevelation, 2.1f, 2f, "短奥秘启示开始")
            .ActivateOnEnter<HailOfThunder>()
            .ActivateOnEnter<DesignatedConductor>();
        ComponentCondition<HailOfThunder>(id + 0x110u, 25.7f, static comp => comp.NumCasts >= 2, "短奥秘启示结束")
            .DeactivateOnExit<HailOfThunder>()
            .DeactivateOnExit<DesignatedConductor>();
        ThirdRail(id + 0x120u, 6.6f);
        ComponentCondition<DeadMansOverdraught>(id + 0x131u, 14.9f, static comp => comp.Counter >= 2u, "第 2 次分散/分摊结算", 100f)
            .DeactivateOnExit<DeadMansOverdraught>()
            .DeactivateOnExit<DeadMansWindpipe>()
            .DeactivateOnExit<DeadMansBlastpipe>()
            .DeactivateOnExit<DeadMansExpress>()
            .DeactivateOnExit<ElectrayShort>()
            .DeactivateOnExit<ElectrayMedium>()
            .DeactivateOnExit<ElectrayLong>()
            .DeactivateOnExit<PlasmaBeam>();
        HeadlightBreath(id + 0x200u, 9.1f);
        Tankbusters(id + 0x210u, 9f);
        ThirdRail(id + 0x220u, 5.5f);
        ComponentCondition<DerailmentSiege>(id + 0x300u, 11f, static comp => comp.NumCasts != 0, "第 1 次踩塔判定")
            .ActivateOnEnter<DerailmentSiege>();
        ComponentCondition<DerailmentSiege>(id + 0x310u, 5.9f, static comp => comp.NumCasts > 5, "第 6 次踩塔判定")
            .DeactivateOnExit<DerailmentSiege>();
        Cast(id + 0x400u, AID.DerailEnrageVisual, 0.2f, 15.1f, "狂暴");
    }

    private State Tankbusters(uint id, float delay, bool activate = true)
    {
        return ComponentCondition<LightningBurst>(id, delay, static comp => comp.NumCasts != 0, "死刑")
            .ActivateOnEnter<LightningBurst>(activate)
            .DeactivateOnExit<LightningBurst>()
            .SetHint(StateMachine.StateHint.Tankbuster);
    }

    private void TowersAndDerail(uint id, float delay, float towerDuration, int lastHit, float derailDelay, bool activate = true, bool skippedTankbusters = false)
    {
        ComponentCondition<DerailmentSiege>(id, delay, static comp => comp.NumCasts != 0, "第 1 次踩塔判定")
            .ActivateOnEnter<Derail>()
            .ActivateOnEnter<DerailmentSiege>(activate)
            .DeactivateOnEnter<LightningBurst>(skippedTankbusters);
        ComponentCondition<DerailmentSiege>(id + 1u, towerDuration, comp => comp.NumCasts >= lastHit, $"第 {lastHit} 次踩塔判定");
        ComponentCondition<Derail>(id + 2u, derailDelay, static comp => comp.NumCasts != 0, "脱轨 + 下一节车厢")
            .DeactivateOnExit<DerailmentSiege>()
            .DeactivateOnExit<Derail>()
            .ExecOnExit<ArenaChanges>(static comp => comp.NextCar());
    }

    private State ThirdRail(uint id, float delay)
    {
        return ComponentCondition<ThirdRail>(id, delay, static comp => comp.NumCasts != 0, "地面圈")
            .ActivateOnEnter<ThirdRailBait>()
            .ActivateOnEnter<ThirdRail>()
            .DeactivateOnExit<ThirdRailBait>()
            .DeactivateOnExit<ThirdRail>();
    }

    private void HeadlightBreath(uint id, float delay, bool activate = true)
    {
        ComponentCondition<Breathlight>(id, delay, static comp => comp.NumCasts != 0, "第 1 次前照灯/吐息")
            .ActivateOnEnter<Breathlight>(activate);
        ComponentCondition<Breathlight>(id + 1u, 2.5f, static comp => comp.NumCasts > 1, "第 2 次前照灯/吐息")
            .DeactivateOnExit<Breathlight>();
    }

    private State Lasers(uint id, float delay, string name)
    {
        bool AnyDone() => (Module.FindComponent<ElectrayLong>()?.NumCasts ?? 0) + (Module.FindComponent<ElectrayMedium>()?.NumCasts ?? 0) + (Module.FindComponent<ElectrayShort>()?.NumCasts ?? 0) != 0;
        return Condition(id, delay, AnyDone, name)
            .ExecOnExit<ElectrayLong>(static comp => comp.NumCasts = 0)
            .ExecOnExit<ElectrayMedium>(static comp => comp.NumCasts = 0)
            .ExecOnExit<ElectrayShort>(static comp => comp.NumCasts = 0);
    }
}
