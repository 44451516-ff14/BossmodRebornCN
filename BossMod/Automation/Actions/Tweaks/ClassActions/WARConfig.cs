namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class WARConfig : ConfigNode
{
    [PropertyDisplay("死斗优先对自己使用（需开启智能选目标，可通过鼠标悬停更换目标）", tooltip: "仅在启用“手动使用的技能加入自定义队列”时生效。加载 Rotation Solver Reborn 后智能选目标会自动关闭，因此本设置也不生效。")]
    public bool HolmgangSelf = true;

    [PropertyDisplay("防止开怪前过早使用飞斧", tooltip: "避免倒计时期间手动按下的飞斧过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyTomahawk = true;
}
