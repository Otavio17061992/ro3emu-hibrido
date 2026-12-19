using System.Text.Json;

namespace Ro3Emu.Server.Data.Config;

/// <summary>The client's BuffBehaviorConfig (data/config/BuffBehaviorConfig.json): an effect a buff or widget shows on a
/// unit (LC_BuffDisplay.AttachGfxWithDisplayConfigId).</summary>
[ConfigTable("BuffBehaviorConfig")]
public readonly partial record struct BuffBehaviorConfig(JsonElement Row)
{
    [ConfigField("_iBuffID")] public partial long BuffId { get; }
    [ConfigField("_iID")] public partial long Id { get; }
    /// <summary>enum_BuffTimeType: 1 Start, 2 Keep, 3 Finish.</summary>
    [ConfigField("_iType")] public partial long Type { get; }
    [ConfigField("_kFxName")] public partial string FxName { get; }
}
