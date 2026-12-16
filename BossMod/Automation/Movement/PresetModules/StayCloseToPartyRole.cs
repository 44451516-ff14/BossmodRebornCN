using System.Globalization;

namespace BossMod.Autorotation.MiscAI;

[PresetModule]
public sealed class StayCloseToPartyRole(IRotationModuleHost manager, Actor player) : PresetModule(manager, player)
{
    public enum Tracks
    {
        Role,
        Range
    }

    public enum RangeDefinition
    {
        OnHitbox
    }

    public static RotationModuleDefinition Definition()
    {
        RotationModuleDefinition def = new("杂项 AI：靠近指定职能的队友", "供 AutoDuty 预设使用。", "AI", "erdelf", RotationModuleQuality.Basic, new(~0ul), 1000);

        def.Define(Tracks.Role).As<Role>("Role", "要靠近的队友职能")
            .AddOption(Role.None, "无")
            .AddOption(Role.Tank, "防护")
            .AddOption(Role.Healer, "治疗")
            .AddOption(Role.Melee, "近战输出")
            .AddOption(Role.Ranged, "远程输出");

        var rangeRef = def.Define(Tracks.Range).As<RangeDefinition>("range", "与队友的距离", renderer: typeof(FakeFloatRenderer));

        rangeRef.AddOption(RangeDefinition.OnHitbox, "停留在目标圈边缘（内外 1 米以内）");
        for (var f = 1.1f; f <= 30f; f = MathF.Round(f + 0.1f, 1))
        {
            rangeRef.AddOption((RangeDefinition)(f * 10f - 10f), internalNameOverride: f.ToString(CultureInfo.InvariantCulture));
        }

        return def;
    }

    public override void Execute(StrategyValues strategy, Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
    {
        var role = strategy.Option(Tracks.Role).As<Role>();
        if (role != Role.None && role != Manager.Player?.Role)
        {
            Actor? roleActor = null;
            var party = World.Party.WithoutSlot(false, true);
            for (var i = 0; i < party.Length; ++i)
            {
                if (party[i].Role == role)
                {
                    roleActor = party[i];
                    break;
                }
            }
            if (roleActor != null)
            {
                var position = roleActor.Position;
                var radius = roleActor.HitboxRadius;
                var range = strategy.Option(Tracks.Range);
                if (range.As<RangeDefinition>() == RangeDefinition.OnHitbox)
                {
                    Hints.GoalZones.Add(p => p.InDonut(position, radius - 1f, radius + 1f) ? 0.5f : 0f);
                }
                else
                {
                    Hints.GoalZones.Add(AIHints.GoalSingleTarget(position, (range.Value.Option + 10f) * 0.1f + roleActor.HitboxRadius, 1f));
                }
            }
        }
    }
}
