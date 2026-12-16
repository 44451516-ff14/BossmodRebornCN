using System.Text.Json;
using System.Text.Json.Nodes;

namespace BossMod.Autorotation;

public static class PlanPresetConverter
{
    public static readonly VersionedJSONSchema PlanSchema = BuildSchema(true);
    public static readonly VersionedJSONSchema PresetSchema = BuildSchema(false);

    private static VersionedJSONSchema BuildSchema(bool plan)
    {
        var res = new VersionedJSONSchema();
        res.Converters.Add((j, _, _) => // v1: StandardWAR -> VeynVAR rename
        {
            Dictionary<string, string> moduleRenames = new() { ["BossMod.Autorotation.StandardWAR"] = "BossMod.Autorotation.VeynWAR" };
            foreach (var m in EnumerateEntriesModules(j, plan))
            {
                RenameKeys(m, moduleRenames);
            }

            return j;
        });
        return res;
    }

    record struct OptionRename(string Module, string Option, string Before, string After);

    // returns always 1 element for plans, or multiple (1 per preset) for preset database
    private static IEnumerable<JsonObject> EnumerateEntriesModules(JsonNode root, bool plan)
    {
        if (plan)
        {
            if (root is JsonObject obj && (obj[nameof(Plan.Modules)] ?? obj["模块"]) is JsonObject modules)
                yield return modules;
        }
        else
        {
            foreach (var preset in root.AsArray())
            {
                if (preset is JsonObject obj && (obj[nameof(Preset.Modules)] ?? obj["模块"]) is JsonObject modules)
                    yield return modules;
            }
        }
    }

    // Older CN builds localized a few serialized track names, including two separate BLM tracks as "冲刺".
    internal static string TrackName(Type module, string name, JsonElement value)
    {
        if (module == typeof(MiscAI.NormalMovement))
            return name switch { "距离" => "Range", "咏唱" => "Cast", _ => name };
        if (name == "即刻咏唱" && (module.IsSubclassOf(typeof(RoleCasterUtility)) || module.IsSubclassOf(typeof(RoleHealerUtility))))
            return "Swiftcast";
        if (name != "冲刺" || (!module.IsSubclassOf(typeof(GenericUtility)) && module != typeof(Utility.RolePvPUtility)))
            return name;
        if (module == typeof(ClassBLMUtility))
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in value.EnumerateArray())
                    if (IsDash(entry))
                        return "Dash";
            }
            else if (IsDash(value))
                return "Dash";
        }
        return "Sprint";

        static bool IsDash(JsonElement entry) => entry.ValueKind == JsonValueKind.String
            ? entry.ValueEquals("Force")
            : entry.TryGetProperty(nameof(StrategyValueTrack.Option), out var option) && option.ValueEquals("Force");
    }

    private static void RenameKeys(JsonObject j, Dictionary<string, string> renames)
    {
        // TODO: net9 - use indexed access to simplify & speed up implementation
        for (int i = 0, cnt = j.Count; i < cnt; ++i)
        {
            string k;
            JsonNode? v;
            using (var e = j.GetEnumerator())
            {
                e.MoveNext();
                (k, v) = e.Current;
            }
            j.Remove(k);
            j.Add(renames.TryGetValue(k, out var renamed) ? renamed : k, v);
        }
    }
}
