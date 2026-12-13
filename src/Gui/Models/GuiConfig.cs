using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.Gui.Models;

public class GuiConfig : GeneralConfig
{
    public HistoryColumnWidths HistoryColumnWidths { get; set; } = new();
    public LogDisplaySettings LogDisplay { get; set; } = new();

    /// <summary>"#RRGGBB", or empty to follow the OS accent color. The theme itself is GeneralConfig.Theme.</summary>
    public string AccentColor { get; set; } = "";
}

/// <summary>How the log tab renders entries; the log file is unaffected and always has full detail.</summary>
public class LogDisplaySettings
{
    public bool ShowTimestampAndLevel { get; set; } = false;
    public bool ShowDebug { get; set; } = false;
    public bool WrapLines { get; set; } = false;
}

public class HistoryColumnWidths
{
    // Shared with GuiThinConfig, which stores the same widths as top-level properties
    public const double DefaultNameWidth = 530;
    public const double DefaultUrlWidth = 530;
    public const double DefaultDateWidth = 150;
    public const double DefaultCountWidth = 100;

    public double NameWidth { get; set; } = DefaultNameWidth;
    public double UrlWidth { get; set; } = DefaultUrlWidth;
    public double DateWidth { get; set; } = DefaultDateWidth;
    public double CountWidth { get; set; } = DefaultCountWidth;
}