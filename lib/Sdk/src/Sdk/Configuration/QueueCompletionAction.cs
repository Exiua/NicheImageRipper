namespace NicheImageRipper.Sdk.Configuration;

/// <summary>What to do once every queued URL has been ripped.</summary>
public enum QueueCompletionAction
{
    /// <summary>Keep running.</summary>
    Nothing,

    /// <summary>Exit the app (the service stops itself).</summary>
    Close,

    /// <summary>Put the computer to sleep.</summary>
    Sleep,

    /// <summary>Hibernate the computer.</summary>
    Hibernate,

    /// <summary>Shut the computer down.</summary>
    Shutdown,
}
