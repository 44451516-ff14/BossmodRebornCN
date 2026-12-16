namespace BossMod.QuestBattle.Dawntrail.ClassJobQuests.VPR;

public enum OID : uint
{
    Keshkwa = 0x429F,
    WanderingGowrow = 0x42A0,
}

[ZoneModuleInfo(BossModuleInfo.Maturity.Contributed, 925, territoryID: 1235)]
internal class FangsOfTheViper(WorldState ws) : QuestBattle(ws)
{
    // Keshkwa also owns the encounter module throughout the lessons, including the conversations between fights.
    public override bool RunDuringBossEncounter => true;

    private static bool StepReached(WorldState.OpDirectorUpdate diru, uint step) => diru.UpdateID == 0x80000015 && diru.Param1 >= step;

    private static QuestObjective Talk(WorldState ws, uint nextStep) => new QuestObjective(ws)
        .Named("与导师交谈")
        .WithInteract((uint)OID.Keshkwa, true)
        .With(obj => obj.OnDirectorUpdate += diru => obj.CompleteIf(StepReached(diru, nextStep)));

    private static QuestObjective Fight(WorldState ws, string name, uint nextStep) => new QuestObjective(ws)
        .Named(name)
        .Hints((player, hints) => hints.PrioritizeAll())
        .With(obj => obj.OnDirectorUpdate += diru => obj.CompleteIf(StepReached(diru, nextStep)));

    public override List<QuestObjective> DefineObjectives(WorldState ws) => [
        Talk(ws, 2),
        Fight(ws, "练习蛇尾击", 3),
        Talk(ws, 4),
        Fight(ws, "练习侧面与背面连击终结技", 6),
        Talk(ws, 7),
        Fight(ws, "练习盘蛇与蛇咬连击", 8),
        new QuestObjective(ws)
            .Named("击败游荡的敌人")
            .Hints((player, hints) => hints.PrioritizeAll())
            .CompleteOnKilled((uint)OID.WanderingGowrow)
    ];
}
