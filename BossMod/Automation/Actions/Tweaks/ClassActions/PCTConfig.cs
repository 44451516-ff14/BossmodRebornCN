namespace BossMod;

[ConfigDisplay(Parent = typeof(ActionTweaksConfig))]
class PCTConfig : ConfigNode
{
    [PropertyDisplay("使画中游与镜头方向对齐", tooltip: "仅在启用“手动使用的技能加入自定义队列”时生效。")]
    public bool AlignDashToCamera = false;
}
