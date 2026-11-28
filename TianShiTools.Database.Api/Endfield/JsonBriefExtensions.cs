using System.Text.Json;
using System.Text.Json.Serialization;
using TianShiTools.AssetBundle.Vfs;

namespace TianShiTools.Database.Api.Endfield;

public readonly record struct MissionRuntimeAssetBrief(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? missionId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? missionName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? missionDescription,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? missionType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? missionImportance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? charId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? sortId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? scope);

public static class JsonBriefExtensions
{
    extension(VfsBlock block)
    {
        private async ValueTask<List<MissionRuntimeAssetBrief>> GetMissionRuntimeAssetBriefAsync(CancellationToken cancellationToken = default)
        {
            var results = new List<MissionRuntimeAssetBrief>();
            foreach (var file in block.Tree.GetFiles("Data/Json/MissionRuntimeAsset"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!block.TryGetFile(file, out var vfsFile)) continue;

                await using var stream = block.OpenVfsExtractStream(vfsFile);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;

                results.Add(new MissionRuntimeAssetBrief(
                    root.TryGetProperty("missionId"u8, out var missionId) ? missionId.Clone() : null,
                    root.TryGetProperty("missionName"u8, out var missionName) ? missionName.Clone() : null,
                    root.TryGetProperty("missionDescription"u8, out var missionDescription) ? missionDescription.Clone() : null,
                    root.TryGetProperty("missionType"u8, out var missionType) ? missionType.Clone() : null,
                    root.TryGetProperty("missionImportance"u8, out var missionImportance) ? missionImportance.Clone() : null,
                    root.TryGetProperty("charId"u8, out var charId) ? charId.Clone() : null,
                    root.TryGetProperty("sortId"u8, out var sortId) ? sortId.Clone() : null,
                    root.TryGetProperty("scope"u8, out var scope) ? scope.Clone() : null));
            }
            return results;
        }

        public async ValueTask<object> GetJsonBriefInfoOfAsync(string type, CancellationToken cancellationToken = default)
        {
            return type switch
            {
                "MissionRuntimeAsset" => await block.GetMissionRuntimeAssetBriefAsync(cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
        }
    }
}
