namespace BossMod.Dawntrail.Ultimate.DMU;

[ConfigDisplay(Order = 0x400, Parent = typeof(DawntrailConfig))]
public sealed class DMUConfig : ConfigNode
{
    [SectionStart("策略设置")]
    [PropertyDisplay("P1 刻印 1 处理策略")]
    public P1GravenImage1Strategy P1GravenImage1 = P1GravenImage1Strategy.GravenImage1LPDU;

    public enum P1GravenImage1Strategy
    {
        [PropertyDisplay("关闭提示")]
        GravenImage1None,

        [PropertyDisplay("LPDU / Kefka Bin (NA)")]
        GravenImage1LPDU,
    }

    [PropertyDisplay("P1 波形炮分组优先级", tooltip: "分组顺序由西向东")]
    [GroupDetails(["1", "2", "3", "4", "5", "6", "7", "8"])]
    [GroupPreset("HHTTMMRR", [3, 2, 1, 0, 4, 5, 6, 7])]
    [GroupPreset("H2 H1 MT OT M1 M2 R1 R2", [2, 3, 1, 0, 4, 5, 6, 7])]
    public GroupAssignmentUnique P1WaveCannonAssignment = new() { Assignments = [3, 2, 1, 0, 4, 5, 6, 7] };

    [PropertyDisplay("P1 波形炮安全点提示", tooltip: "大致显示诱导站位")]
    public bool P1WaveCannonHints = false;

    [PropertyDisplay("P1 刻印 1 击退前站位提示", tooltip: "除击退落点外，也显示击退前的站位")]
    public bool P1GravenImage1KnockbackAdditionalHints = false;

    public enum P1DoubleTroubleStrategy
    {
        [PropertyDisplay("关闭提示")]
        DoubleTroubleNone,

        [PropertyDisplay("LPDU")]
        DoubleTroubleLPDU,

        [PropertyDisplay("Kefka Bin (NA)")]
        DoubleTroubleKefkaBin
    }

    [PropertyDisplay("P1 Double Trouble 处理策略")]
    public P1DoubleTroubleStrategy P1DoubleTrouble = P1DoubleTroubleStrategy.DoubleTroubleLPDU;

    [PropertyDisplay("P1 Double Trouble 击退安全点提示", tooltip: "显示分摊大致站位，可能仍需微调")]
    public bool P1DoubleTroubleKnockbackHints = false;

    public enum P1GravenImage2Strategy
    {
        [PropertyDisplay("关闭提示")]
        GravenImage2None,

        [PropertyDisplay("LPDU 刻印 2 贪输出处理")]
        GravenImage2LPDUUptime,

        [PropertyDisplay("Kefka Bin (NA)")]
        GravenImage2KefkaBin,
    }

    [PropertyDisplay("P1 刻印 2 处理策略")]
    public P1GravenImage2Strategy P1GravenImage2 = P1GravenImage2Strategy.GravenImage2LPDUUptime;

    public enum P1TeleTrouncingStrategy
    {
        [PropertyDisplay("关闭提示")]
        TeleTrouncingNone,

        [PropertyDisplay("改版 Xolo")]
        Modified_Xolo,

        [PropertyDisplay("Freaky 顺时针箭头方块（旋转木马）")]
        Freaky_Arrow,
    }

    [PropertyDisplay("P1 TeleTrouncing 处理策略")]
    public P1TeleTrouncingStrategy P1TeleTrouncing = P1TeleTrouncingStrategy.Modified_Xolo;

    [PropertyDisplay("P1 TeleTrouncing 固定站位")]
    public bool P1TeleTrouncingStaticSpots = true;

    [PropertyDisplay("P1 刻印 3 处理策略")]
    public P1GravenImage3Strategy P1GravenImage3 = P1GravenImage3Strategy.GravenImage3LPDU;

    public enum P1GravenImage3Strategy
    {
        [PropertyDisplay("关闭提示")]
        GravenImage3None,

        [PropertyDisplay("LPDU")]
        GravenImage3LPDU,

        [PropertyDisplay("Kefka Bin (NA)")]
        GravenImage3KefkaBin,
    }

    public enum P2ForsakenStrategy
    {
        [PropertyDisplay("EU meow 无脑打法（无标点）")]
        Meow_Markerless,

        [PropertyDisplay("EU meow 无脑打法（DN ZENITH 标点）")]
        Meow_DN_ZENITH_Markers,

        [PropertyDisplay("NA Kroxy-Rinon（341 近战机动）")]
        Kroxy_Rinon_Melee_Flex,

        [PropertyDisplay("关闭提示")]
        ForsakenNone,
    }

    [PropertyDisplay("P2 Forsaken 处理策略")]
    public P2ForsakenStrategy P2Forsaken = P2ForsakenStrategy.Meow_Markerless;

    public enum P2ForsakenFinalBaitStrategy
    {
        [PropertyDisplay("以第 8 组中点为基准")]
        RelativeToSet8Midpoint,

        [PropertyDisplay("在 A 点诱导（WTFDIG）")]
        AtWaymarkA,
    }

    [PropertyDisplay("P2 Forsaken 最后一次诱导（第 9 组）")]
    public P2ForsakenFinalBaitStrategy P2ForsakenFinalBait = P2ForsakenFinalBaitStrategy.RelativeToSet8Midpoint;

    public enum P2TrineStrategy
    {
        [PropertyDisplay("关闭提示")]
        TrineNone,

        [PropertyDisplay("中间 Trine（从 A 顺时针或从 1 逆时针取第一个）")]
        MidTrines,
    }

    [PropertyDisplay("P2 Trine 处理策略")]
    public P2TrineStrategy P2Trine = P2TrineStrategy.MidTrines;

    [PropertyDisplay("P3 决战交换坦克", tooltip: "交换后 ST 去卡奥斯，MT 去艾克斯迪司")]
    public bool P3DecisiveBattleSwapTanks = false;

    public enum P3CrystalsStrategy
    {
        [PropertyDisplay("关闭提示")]
        CrystalsNone,

        [PropertyDisplay("Kefka Bin（NA）- 八人分摊，坦克 LB3")]
        KefkaBinLB3,

        [PropertyDisplay("LPDU (EU)")]
        LPDU,
    }

    [PropertyDisplay("P3 水晶处理策略")]
    public P3CrystalsStrategy P3Crystals = P3CrystalsStrategy.KefkaBinLB3;

    public enum P3BlackHoleStrategy
    {
        [PropertyDisplay("关闭提示")]
        BlackHoleNone,

        [PropertyDisplay("D → S → A（NA Kefka Bin / 旧版黑洞）")]
        DSA,

        [PropertyDisplay("S>D>A")]
        SDA,
    }

    [PropertyDisplay("P3 黑洞顺序")]
    public P3BlackHoleStrategy P3BlackHole = P3BlackHoleStrategy.DSA;

    public enum P3BlackHoleAimStrategy
    {
        [PropertyDisplay("顺时针")]
        Clockwise,

        [PropertyDisplay("逆时针")]
        CounterClockwise,

        [PropertyDisplay("朝外")]
        Outward,
    }

    [PropertyDisplay("P3 黑洞激光诱导方向")]
    public P3BlackHoleAimStrategy P3BlackHoleAim = P3BlackHoleAimStrategy.Clockwise;

    public enum P3StompAMoleStrategy
    {
        [PropertyDisplay("关闭提示")]
        StompAMoleNone,

        [PropertyDisplay("Kefka Bin（NA）- G1 左 / G2 右")]
        KefkaBinSplit,

        [PropertyDisplay("LPDU（EU）- 坦克和近战左 / 治疗和远程右")]
        LPDURole,
    }

    [PropertyDisplay("P3 Stomp-a-Mole / 冰魔法处理策略")]
    public P3StompAMoleStrategy P3StompAMole = P3StompAMoleStrategy.KefkaBinSplit;

    [PropertyDisplay("P4 凯夫卡提示")]
    public bool P4KefkaSaysHints = true;

    public enum P5Strategy
    {
        [PropertyDisplay("关闭提示")]
        P5None,

        [PropertyDisplay("Kefka Bin (NA)")]
        KefkaBin,

        [PropertyDisplay("LPDU (EU)")]
        LPDU,
    }

    [PropertyDisplay("P5 处理策略")]
    public P5Strategy P5Strat = P5Strategy.KefkaBin;

    [PropertyDisplay("P5 Maddening Orchestra 第二轮诱导优先级（左 → 中 → 右）")]
    [GroupDetails(["1", "2", "3", "4", "5", "6", "7", "8"])]
    [GroupPreset("H1 H2 M1 M2 R1 R2（从左到右）", [6, 7, 0, 1, 2, 3, 4, 5])]
    public GroupAssignmentUnique P5MaddeningOrchestraPriority = new() { Assignments = [6, 7, 0, 1, 2, 3, 4, 5] };

    [SectionStart("AI 设置")]
    [PropertyDisplay("P1 Revolting Ruin III 始终以正北为基准", tooltip: "用于 AI 和死刑提示")]
    public bool P1RevoltingRuinIIIAlwaysAroundTrueNorth = true;

    [PropertyDisplay("P1 Revolting Ruin III 首次诱导", tooltip: "指定开场负责诱导的坦克")]
    [PropertyCombo("MT", "OT")]
    public bool P1RevoltingRuinIIIBait1OT = false;

    [PropertyDisplay("P1 Hyperdrive 始终以正北为基准", tooltip: "用于 AI 和死刑提示")]
    public bool P1HyperDriveAlwaysAroundTrueNorth = true;

    [PropertyDisplay("P1 Hyperdrive 首次诱导", tooltip: "指定第一次负责诱导的坦克")]
    [PropertyCombo("MT", "OT")]
    public bool P1HyperDriveBait1OT = false;

    [PropertyDisplay("P1 Hyperdrive 第二次诱导", tooltip: "指定第二次负责诱导的坦克")]
    [PropertyCombo("MT", "OT")]
    public bool P1HyperDriveBait2OT = false;
}
