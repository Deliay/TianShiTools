using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayEtherBuffer(
    EtherSubmitBuffShowTable showTable,
    EtherSubmitGlobalEffectTable effectTable,
    string effectId) : IAggregatable
{
    public EtherSubmitGlobalEffect Effect => effectTable[effectId];
    public EtherSubmitBuffShow Display => showTable[effectId];
    public AttributeContainer Aggregate()
    {
        var container = new AttributeContainer();
        var source = new AttributeSource(
            Display.effectTitle, "Buffer", Display.effectContentText);
        foreach (var attributeBlackboard in Effect.blackboard)
        {
            container.Add(source, attributeBlackboard);
        }

        return container;
    }
}