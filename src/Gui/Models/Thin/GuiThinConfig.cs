using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NicheImageRipper.Core.Utility;
using NicheImageRipper.Sdk.Utility;


namespace NicheImageRipper.Gui.Models.Thin;

public class GuiThinConfig
{
    private static string ConfigPath => AppData.GetPath("config.json");
    
    public static GuiThinConfig Instance { get; } = GetOrLoadConfig();
    
    public string ApiKey { get; set; } = "";
    public string EndpointUri { get; set; } = "";
    
    public double NameWidth { get; set; } = HistoryColumnWidths.DefaultNameWidth;
    public double UrlWidth { get; set; } = HistoryColumnWidths.DefaultUrlWidth;
    public double DateWidth { get; set; } = HistoryColumnWidths.DefaultDateWidth;
    public double CountWidth { get; set; } = HistoryColumnWidths.DefaultCountWidth;

    public LogDisplaySettings LogDisplay { get; set; } = new();

    public string Theme { get; set; } = "System";
    public string AccentColor { get; set; } = "";
    
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtraData { get; set; }

    public void Save()
    {
        JsonUtility.Serialize(ConfigPath, this);
    }

    private static GuiThinConfig GetOrLoadConfig()
    {
        if (!File.Exists(ConfigPath))
        {
            return new GuiThinConfig();
        }

        var config = JsonUtility.Deserialize<GuiThinConfig>(ConfigPath);
        return config ?? new GuiThinConfig();

    }
}