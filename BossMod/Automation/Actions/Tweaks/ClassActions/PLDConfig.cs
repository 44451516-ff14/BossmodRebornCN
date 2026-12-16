namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class PLDConfig : ConfigNode
{
    [PropertyDisplay("防止开怪前过早使用圣灵", tooltip: "避免倒计时期间手动按下的圣灵过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyHolySpirit = true;

    [PropertyDisplay("防止开怪前过早使用投盾（未解锁圣灵时）", tooltip: "避免倒计时期间手动按下的投盾过早生效。仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool ForbidEarlyShieldLob = true;

    public enum WingsBehavior : uint
    {
        [PropertyDisplay("游戏默认（角色相对，向后）")]
        Default = 0,

        [PropertyDisplay("角色相对，向前")]
        CharacterForward = 1,

        [PropertyDisplay("镜头相对，向后")]
        CameraBackward = 2,

        [PropertyDisplay("镜头相对，向前")]
        CameraForward = 3,
    }

    [PropertyDisplay("武装戍卫方向", tooltip: "仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public WingsBehavior Wings = WingsBehavior.Default;
}
