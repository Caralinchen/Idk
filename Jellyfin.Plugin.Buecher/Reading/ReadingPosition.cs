using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Überträgt den Fortschritt an Jellyfin, damit angefangene Bücher dort unter "Weiterlesen" stehen.</summary>
public sealed class ReadingPosition
{
    // Der eingebaute EPUB-Reader rechnet genauso: Ein ganzes Buch gilt als eine Sekunde.
    private const long WholeBook = TimeSpan.TicksPerSecond;

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;

    public ReadingPosition(ILibraryManager libraryManager, IUserManager userManager, IUserDataManager userDataManager)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
    }

    /// <summary>Setzt den Fortschritt. Liefert false, wenn der Benutzer das Buch nicht sehen darf.</summary>
    public bool Set(Guid userId, Guid itemId, double percent)
    {
        var user = _userManager.GetUserById(userId);
        var book = _libraryManager.GetItemById<Book>(itemId, userId);
        if (user is null || book is null || _userDataManager.GetUserData(user, book) is not { } data)
        {
            return false;
        }

        data.PlaybackPositionTicks = Ticks(percent);
        if (percent > 0)
        {
            data.LastPlayedDate = DateTime.UtcNow;
        }

        _userDataManager.SaveUserData(user, book, data, UserDataSaveReason.PlaybackProgress, CancellationToken.None);
        return true;
    }

    /// <summary>Rechnet Prozent in Jellyfins Zeiteinheit um. Auch die erste Seite zählt als angefangen.</summary>
    public static long Ticks(double percent) => percent <= 0 ? 0 : Math.Clamp((long)(WholeBook * percent / 100), 1, WholeBook);
}
