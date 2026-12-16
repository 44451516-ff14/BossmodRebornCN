namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class GNBConfig : ConfigNode
{
    [PropertyDisplay("防止开怪前过早使用闪雷弹", tooltip: "避免倒计时期间手动按下的闪雷弹过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyLightningShot = true;
}
