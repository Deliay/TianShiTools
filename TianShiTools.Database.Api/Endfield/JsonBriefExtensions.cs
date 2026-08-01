using System.Text.Json;
using System.Text.Json.Nodes;
using TianShiTools.AssetBundle.Vfs;

namespace TianShiTools.Database.Api.Endfield;

public static class JsonBriefExtensions
{
    extension(VfsBlock block)
    {
        private IEnumerable<object> GetMissionRuntimeAssetBrief()
        {
            foreach (var file in block.Tree.GetFiles("Data/Json/MissionRuntimeAsset"))
            {
                if (!block.TryGetFile(file, out var vfsFile)) continue;
                
                var json = JsonSerializer.Deserialize<JsonObject>(block.OpenVfsExtractStream(vfsFile));
                if (json is null) continue;
                var node = new JsonObject();
                if (json.TryGetPropertyValue("missionId", out var missionId)) node.Add(nameof(missionId), missionId?.DeepClone());
                if (json.TryGetPropertyValue("missionName", out var missionName)) node.Add(nameof(missionName), missionName?.DeepClone());
                if (json.TryGetPropertyValue("missionDescription", out var missionDescription)) node.Add(nameof(missionDescription), missionDescription?.DeepClone());
                if (json.TryGetPropertyValue("missionType", out var missionType)) node.Add(nameof(missionType), missionType?.DeepClone());
                if (json.TryGetPropertyValue("missionImportance", out var missionImportance)) node.Add(nameof(missionImportance), missionImportance?.DeepClone());
                if (json.TryGetPropertyValue("charId", out var charId)) node.Add(nameof(charId), charId?.DeepClone());
                if (json.TryGetPropertyValue("sortId", out var sortId)) node.Add(nameof(sortId), sortId?.DeepClone());
                if (json.TryGetPropertyValue("scope", out var scope)) node.Add(nameof(scope), scope?.DeepClone());
                yield return node;
            }
        }
        
        public IEnumerable<object> GetJsonBriefInfoOf(string type)
        {
            return type switch
            {
                "MissionRuntimeAsset" => block.GetMissionRuntimeAssetBrief(),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
        }
    }
}
