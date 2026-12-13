using OpenQA.Selenium;

namespace NicheImageRipper.Sdk.SiteParsing;

public class LazyLoadArgs
{
    /// <summary>Pixels scrolled per step unless a parser picks its own.</summary>
    public const int DefaultIncrement = 2500;

    /// <summary>Half the default step, for pages that only load images close to the viewport.</summary>
    public const int FineIncrement = 1250;

    /// <summary>Milliseconds to wait after each scroll unless a parser picks its own.</summary>
    public const int DefaultScrollPauseTime = 500;

    public bool ScrollBy { get; set; } = false;
    public int Increment { get; set; } = DefaultIncrement;
    public int ScrollPauseTime { get; set; } = DefaultScrollPauseTime;
    public int ScrollBack { get; set; } = 0;
    public bool ReScroll { get; set; } = false;
    public By? StopElement { get; set; } = null;
}