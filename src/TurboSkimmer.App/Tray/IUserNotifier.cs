namespace TurboSkimmer.Tray;

/// <summary>How important a message for the user is. It chooses the icon of the tray balloon.</summary>
internal enum NoticeKind
{
    /// <summary>Information, for example "Turbo Skimmer found no text to redraw on the screen."</summary>
    Info,

    /// <summary>Something did not work as the user expected, but the app works.</summary>
    Warning,

    /// <summary>Something failed. The details are in errors.log.</summary>
    Error,
}

/// <summary>Shows a short plain-English message to the user without a window (in the app: a tray balloon).</summary>
internal interface IUserNotifier
{
    /// <summary>Shows the message. It never throws.</summary>
    /// <param name="text">Plain English for a non-technical user. Never screen text (R17).</param>
    /// <param name="kind">The importance of the message.</param>
    void Notify(string text, NoticeKind kind);
}
