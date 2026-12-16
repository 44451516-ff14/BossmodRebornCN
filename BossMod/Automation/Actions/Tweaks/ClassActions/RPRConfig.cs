namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class RPRConfig : ConfigNode
{
    [PropertyDisplay("防止开怪前过早使用勾刃", tooltip: "避免倒计时期间手动按下的勾刃过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyHarpe = true;

    [PropertyDisplay("使地狱入境和地狱出境与镜头方向对齐", tooltip: "仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool AlignDashToCamera = false;
}
