using System.ComponentModel;

namespace DareMediaDownloader.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    private string _currentLanguage = "sr";

    private static readonly Dictionary<string, string> Serbian = new()
    {
        ["AppTitle"] = "Dare Media Downloader V3.0.3.1",
        ["AppSubtitle"] = "Autor: Darko Tadić — Besplatan, portabilan i pristupačan program za audio i video sadržaj (GNU GPL-3.0-only)",
        ["MenuProgram"] = "_Program",
        ["MenuTabs"] = "_Kartice",
        ["MenuTools"] = "_Alati",
        ["MenuHelp"] = "_Pomoć",
        ["MenuOpenFolder"] = "Otvori _folder za preuzimanje",
        ["MenuExit"] = "_Izlaz (Alt+F4)",
        ["MenuCheckUpdates"] = "Proveri _ažuriranje programa",
        ["MenuUpdateYtDlp"] = "Ažuriraj _yt-dlp komponentu",
        ["MenuRefreshStats"] = "Osveži _statistiku sa GitHub-a",
        ["BtnQuickSearch"] = "Pretraga (Ctrl+F)",
        ["BtnOpenFolder"] = "Otvori folder",

        ["TabHome"] = "1. Početna",
        ["TabSearch"] = "2. Pretraživanje",
        ["TabAudio"] = "3. Audio",
        ["TabVideo"] = "4. Video",
        ["TabPlaylists"] = "5. Plejliste",
        ["TabDownloads"] = "6. Preuzimanja",
        ["TabHistory"] = "7. Istorija",
        ["TabSettings"] = "8. Podešavanja",
        ["TabHelp"] = "9. Pomoć i informacije",
        ["TabStats"] = "Statistika",

        ["HomeWelcome"] = "Dobrodošli u Dare Media Downloader V3.0.3.1",
        ["HomeDesc"] = "Pretražujte pevače, pesme, albume, plejliste i emisije ili nalepite direktan link za preuzimanje.",
        ["HomeQuickLabel"] = "_Brza pretraga ili URL adresa (pevač, pesma, plejlista ili link):",
        ["BtnSearchContent"] = "Pretraži sadržaj",
        ["BtnDownloadAudio"] = "Preuzmi Audio (MP3)",
        ["BtnDownloadVideo"] = "Preuzmi Video",

        ["SearchQueryLabel"] = "_Pojam za pretragu (pevač, pesma, album, grupa, plejlista, emisija):",
        ["SearchScopeLabel"] = "_Izvor i tip pretrage:",
        ["SearchLimitLabel"] = "_Broj:",
        ["BtnSearch"] = "Pretraži",
        ["BtnDownloadSelectedAudio"] = "Preuzmi izabrano (Audio)",
        ["BtnDownloadSelectedVideo"] = "Preuzmi izabrano (Video)",
        ["BtnOpenPlaylist"] = "Otvori plejlistu",
        ["BtnSelectAll"] = "Izaberi sve",
        ["BtnClearSelection"] = "Poništi izbor",

        ["CtxDownloadAudio"] = "Preuzmi kao Audio",
        ["CtxDownloadVideo"] = "Preuzmi kao Video",
        ["CtxAddToQueueAudio"] = "Dodaj u red preuzimanja (Audio)",
        ["CtxAddToQueueVideo"] = "Dodaj u red preuzimanja (Video)",
        ["CtxCopyLink"] = "Kopiraj link",
        ["CtxShowInfo"] = "Prikaži informacije",
        ["CtxOpenPlaylist"] = "Otvori u kartici Plejliste",

        ["StatsTitle"] = "Statistika preuzimanja aplikacije (GitHub Releases)",
        ["StatsExeLabel"] = "Preuzimanja EXE paketa",
        ["StatsZipLabel"] = "Preuzimanja Portable ZIP paketa",
        ["StatsTotalLabel"] = "Ukupno preuzimanja izdanja",
        ["StatsRefreshBtn"] = "Osveži statistiku",
        ["StatsOpenRepoBtn"] = "Otvori GitHub repozitorijum",
        ["StatsDisclaimer"] = "Napomena: Prikazani podaci potiču direktno sa javnog GitHub Releases API-ja bez potrebe za prijavom ili tokenom. Broj preuzimanja predstavlja broj preuzimanja datoteka izdanja i ne predstavlja pouzdanu evidenciju jedinstvenih korisnika.",

        ["SettingsTitle"] = "Podešavanja programa",
        ["BtnSaveSettings"] = "Sačuvaj podešavanja",
        ["BtnResetSettings"] = "Vrati podrazumevana podešavanja",

        ["HelpAuthorBio"] = "Dare Media Downloader je besplatan, otvorenog koda (GNU GPL-3.0-only) projekat namenjen pretraživanju i preuzimanju audio i video sadržaja. Autor programa, Darko Tadić, nije profesionalni programer, već ljubitelj računara, telefona i razvoja korisnih, pristupačnih aplikacija.",
        ["BtnCheckUpdates"] = "Proveri novu verziju programa",
        ["BtnUpdateYtDlp"] = "Proveri / Ažuriraj yt-dlp",
        ["Ready"] = "Spremno za rad."
    };

    private static readonly Dictionary<string, string> English = new()
    {
        ["AppTitle"] = "Dare Media Downloader V3.0.3.1",
        ["AppSubtitle"] = "Author: Darko Tadić — Free, portable and accessible audio & video downloader (GNU GPL-3.0-only)",
        ["MenuProgram"] = "_Program",
        ["MenuTabs"] = "_Tabs",
        ["MenuTools"] = "_Tools",
        ["MenuHelp"] = "_Help",
        ["MenuOpenFolder"] = "Open _Downloads Folder",
        ["MenuExit"] = "E_xit (Alt+F4)",
        ["MenuCheckUpdates"] = "Check for _App Updates",
        ["MenuUpdateYtDlp"] = "Update _yt-dlp Engine",
        ["MenuRefreshStats"] = "Refresh GitHub _Statistics",
        ["BtnQuickSearch"] = "Search (Ctrl+F)",
        ["BtnOpenFolder"] = "Open Folder",

        ["TabHome"] = "1. Home",
        ["TabSearch"] = "2. Search",
        ["TabAudio"] = "3. Audio",
        ["TabVideo"] = "4. Video",
        ["TabPlaylists"] = "5. Playlists",
        ["TabDownloads"] = "6. Downloads",
        ["TabHistory"] = "7. History",
        ["TabSettings"] = "8. Settings",
        ["TabHelp"] = "9. Help & About",
        ["TabStats"] = "Statistics",

        ["HomeWelcome"] = "Welcome to Dare Media Downloader V3.0.3.1",
        ["HomeDesc"] = "Search artists, songs, albums, playlists, and videos or paste a direct URL to download.",
        ["HomeQuickLabel"] = "_Quick search or URL (artist, song, playlist, or link):",
        ["BtnSearchContent"] = "Search Content",
        ["BtnDownloadAudio"] = "Download Audio (MP3)",
        ["BtnDownloadVideo"] = "Download Video",

        ["SearchQueryLabel"] = "_Search query (artist, song, album, band, playlist, show):",
        ["SearchScopeLabel"] = "_Source and search type:",
        ["SearchLimitLabel"] = "_Limit:",
        ["BtnSearch"] = "Search",
        ["BtnDownloadSelectedAudio"] = "Download Selected (Audio)",
        ["BtnDownloadSelectedVideo"] = "Download Selected (Video)",
        ["BtnOpenPlaylist"] = "Open Playlist",
        ["BtnSelectAll"] = "Select All",
        ["BtnClearSelection"] = "Clear Selection",

        ["CtxDownloadAudio"] = "Download as Audio",
        ["CtxDownloadVideo"] = "Download as Video",
        ["CtxAddToQueueAudio"] = "Add to Download Queue (Audio)",
        ["CtxAddToQueueVideo"] = "Add to Download Queue (Video)",
        ["CtxCopyLink"] = "Copy Link",
        ["CtxShowInfo"] = "Show Details",
        ["CtxOpenPlaylist"] = "Open in Playlists Tab",

        ["StatsTitle"] = "Application Download Statistics (GitHub Releases)",
        ["StatsExeLabel"] = "EXE Package Downloads",
        ["StatsZipLabel"] = "Portable ZIP Downloads",
        ["StatsTotalLabel"] = "Total Release Downloads",
        ["StatsRefreshBtn"] = "Refresh Statistics",
        ["StatsOpenRepoBtn"] = "Open GitHub Repository",
        ["StatsDisclaimer"] = "Note: Statistics are fetched directly from the public GitHub Releases API without requiring login or a token. Download counts represent raw release asset downloads and do not represent unique users.",

        ["SettingsTitle"] = "Application Settings",
        ["BtnSaveSettings"] = "Save Settings",
        ["BtnResetSettings"] = "Reset to Defaults",

        ["HelpAuthorBio"] = "Dare Media Downloader is a free, open-source (GNU GPL-3.0-only) project for searching and downloading audio and video content. The author, Darko Tadić, is not a professional programmer, but an enthusiast of computers, phones, and building useful, accessible applications.",
        ["BtnCheckUpdates"] = "Check for App Updates",
        ["BtnUpdateYtDlp"] = "Check / Update yt-dlp",
        ["Ready"] = "Ready."
    };

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            var normalized = string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "sr";
            if (_currentLanguage != normalized)
            {
                _currentLanguage = normalized;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            }
        }
    }

    public string this[string key]
    {
        get
        {
            var dict = _currentLanguage == "en" ? English : Serbian;
            return dict.TryGetValue(key, out var val) ? val : key;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
