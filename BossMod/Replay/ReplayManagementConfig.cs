using Dalamud.Interface;

namespace BossMod;

[ConfigDisplay(Name = "回放设置", Order = 0)]
public sealed class ReplayManagementConfig : ConfigNode
{
    [SectionStart("录制", icon: FontAwesomeIcon.Video)]
    [PropertyDisplay("显示回放管理窗口")]
    public bool ShowUI = false;

    [PropertyDisplay("进入或录制缺少完整模块的副本时，在聊天栏中提醒")]
    public bool ImportantDutyAlert = true;

    [PropertyDisplay("在副本或野外模块开始和结束时自动开始和停止录制")]
    public bool AutoRecord2 = true;

    [PropertyDisplay("在播放任务记录器回放时自动录制", depends: nameof(AutoRecord2))]
    public bool AutoARR = false;

    [PropertyDisplay("匿名化录像", tooltip: "若关闭此选项，录像会包含你本人及录制期间看到的其他玩家的可识别信息，包括名称与 Content ID。")]
    public bool Anonymize = false;

    [PropertyDisplay("最大保存录像数量", tooltip: "设为 0 可保留所有回放。")]
    [PropertySlider(0, 1000)]
    public int MaxReplays = 0;

    [PropertyDisplay("录制日志的格式")]
    public ReplayLogFormat WorldLogFormat = ReplayLogFormat.BinaryCompressed;

    [SectionStart("数据包", icon: FontAwesomeIcon.NetworkWired)]
    [PropertyDisplay("在录像中记录和存储服务器数据包")]
    public bool RecordServerPackets = false;

    [PropertyDisplay("录制时过滤高频服务器数据包（移动、HP/MP、背包）", depends: nameof(RecordServerPackets))]
    public bool FilterNoisyServerPackets = false;

    [PropertyDisplay("将服务器数据包导出到 dalamud.log")]
    public bool DumpServerPackets = false;

    [PropertyDisplay("导出到dalamud.log时忽略其他玩家的数据包", depends: nameof(DumpServerPackets))]
    public bool DumpServerPacketsPlayerOnly = false;

    [PropertyDisplay("将客户端数据包导出到dalamud.log")]
    public bool DumpClientPackets = false;
    public string ReplayFolder = "";
    public float ViewerSplit = 0.45f;
    public int ViewerLanes = 831;
}
