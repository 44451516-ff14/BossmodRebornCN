namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class SCHConfig : ConfigNode
{
    [PropertyDisplay("防止开怪前过早使用气炎法", tooltip: "避免倒计时期间手动按下的气炎法过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyBroil = true;
}
