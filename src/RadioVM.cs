using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordRadio
{
    public sealed class RadioVM : ViewModel
    {
        private const string LegacyLinkCategory = "Links";
        private const string StationsCategory = ":stations";
        private const string VanillaCategory = ":vanilla";
        private const string VanillaPlaylistName = "Vanilla Songs";
        private const string AutoLanguage = "auto";
        private static readonly string[] LocalizedProperties =
        {
            nameof(Title), nameof(CreateText), nameof(DeleteText), nameof(CancelText), nameof(ResumeGameText),
            nameof(NamePrompt), nameof(DialogTitle), nameof(DialogAction), nameof(DeleteQuestion),
            nameof(NameError), nameof(PreviousText), nameof(NextText), nameof(ShuffleText), nameof(RepeatText),
            nameof(CloseText), nameof(FolderText), nameof(RefreshText), nameof(EmptyText), nameof(VolumeText),
            nameof(AddStationText), nameof(CountryScanText), nameof(SavedStationsText), nameof(StationAddressText), nameof(PasteLinkText), nameof(SettingsText), nameof(GameMusicText), nameof(GameMusicHintOn), nameof(GameMusicHintOff)
        };
        private static readonly HashSet<string> ReservedNames = new HashSet<string>(new[]
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
            "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"
        }, StringComparer.OrdinalIgnoreCase);

        private string _playlistName = "";
        private bool _creating;
        private bool _editingStation;
        private bool _choosingCountry;
        private string _countryCode;
        private List<Song> _countryResults;
        private Task<(string Name, Uri Address)[]> _countryRequest;
        private CancellationTokenSource _countryCancellation;
        private string _stationAddress = "";
        private bool _deletingSong;
        private Song _dialogSong;
        private bool _gameMusicPending;
        private bool _choosingLanguage;
        private bool _showGameMusicHint;
        private readonly RadioText _text = new RadioText();
        private string _dialogCategory;
        private readonly RadioStorage _storage;
        private readonly RadioAudio _audio;
        private readonly Action _updateInput;
        private readonly Random _random = new Random();
        private readonly List<Song> _shuffleRemaining = new List<Song>();
        private readonly Stack<Song> _shuffleHistory = new Stack<Song>();
        private List<Song> _songs = new List<Song>();
        private List<Song> _visibleSongs = new List<Song>();
        private List<string> _categories = new List<string>();
        private Song _current;
        private int _category;
        private long _saveAt;
        private bool _playbackError;
        private bool _volumePending;
        private Action _audioAction;

        internal RadioVM(RadioStorage storage, RadioAudio audio, Action updateInput)
        {
            _storage = storage;
            _audio = audio;
            _updateInput = updateInput;
            _text.Select(_storage.Language, BannerlordConfig.Language);
            _storage.Log("Radio language: " + _text.LanguageId);
            ScanLibrary(null, restoreVanillaSelection: true);
        }

        [DataSourceProperty] public MBBindingList<RadioRowVM> Rows { get; } = new MBBindingList<RadioRowVM>();

        [DataSourceProperty] public MBBindingList<RadioRowVM> Categories { get; } = new MBBindingList<RadioRowVM>();
        [DataSourceProperty] public MBBindingList<RadioRowVM> Countries { get; } = new MBBindingList<RadioRowVM>();
        [DataSourceProperty] public MBBindingList<RadioRowVM> Languages { get; } = new MBBindingList<RadioRowVM>();
        [DataSourceProperty] public string SettingsText => _text["Settings"];
        [DataSourceProperty] public bool GameMusicEnabled => !_storage.MuteGameMusic;
        [DataSourceProperty] public string PasteLinkText => _text["PasteLink"];
        [DataSourceProperty] public string GameMusicText => _text[GameMusicEnabled ? "GameMusicOn" : "GameMusicOff"];
        [DataSourceProperty] public bool ShowGameMusicHint => _showGameMusicHint;
        [DataSourceProperty] public string GameMusicHintOn => _text["GameMusicHintOn"];
        [DataSourceProperty] public string GameMusicHintOff => _text["GameMusicHintOff"];
        [DataSourceProperty] public string CreateText => _text["CreateList"];
        [DataSourceProperty] public string DeleteText => _text["DeleteList"];
        [DataSourceProperty] public string CancelText => _text["Cancel"];
        [DataSourceProperty] public string ResumeGameText => _text["GamePaused"];
        [DataSourceProperty] public string NamePrompt => _text[_choosingCountry ? "CountryCodePrompt" : _editingStation ? "StationName" : _dialogSong != null ? "SongName" : "ListName"];
        [DataSourceProperty] public string DialogTitle => _text[_choosingCountry ? "CountryScan" : _editingStation ? (_dialogSong == null ? "AddStation" : "EditStation") : _dialogSong != null ? (_deletingSong ? "RemoveSong" : "RenameSong") : _creating ? "CreateList" : "DeleteList"];
        [DataSourceProperty] public string DialogAction => _text[_choosingCountry ? "CountryScan" : _editingStation ? "SaveSongName" : _dialogSong != null ? (_deletingSong ? "RemoveSong" : "SaveSongName") : _creating ? "Create" : "DeleteList"];
        [DataSourceProperty] public string DeleteQuestion => _deletingSong
            ? string.Format(_text["RemoveSongQuestion"], Trim(_dialogSong.Name, 85))
            : string.Format(_text["DeleteQuestion"], _dialogCategory == null ? "" : CategoryLabel(_dialogCategory));
        [DataSourceProperty] public bool IsCreating => _creating || _choosingCountry || _editingStation || (_dialogSong != null && !_deletingSong);
        [DataSourceProperty] public bool IsDeleting => _dialogCategory != null || _deletingSong;
        [DataSourceProperty] public bool IsChoosingCountry => _choosingCountry;
        [DataSourceProperty] public bool IsPlaylistDialogOpen => !_choosingCountry && (IsCreating || IsDeleting);
        [DataSourceProperty] public bool IsChoosingLanguage => _choosingLanguage;
        [DataSourceProperty] public bool IsDialogOpen => IsPlaylistDialogOpen || IsChoosingLanguage || IsChoosingCountry;
        [DataSourceProperty] public bool IsFolderListSelected => SelectedCategory != null && SelectedCategory != VanillaCategory && !IsStationsSelected;
        [DataSourceProperty] public bool IsStationsSelected => SelectedCategory == StationsCategory;
        [DataSourceProperty] public bool ShowingCountry => IsStationsSelected && (_countryResults != null || _countryRequest != null);
        [DataSourceProperty] public bool CanScanCountry => _countryRequest == null;
        [DataSourceProperty] public string CountryScanText => _text[CanScanCountry ? "CountryScan" : "CountryScanning"];
        [DataSourceProperty] public string SavedStationsText => _text["SavedStations"];
        [DataSourceProperty] public bool IsEditingStation => _editingStation;
        [DataSourceProperty] public string AddStationText => _text["AddStation"];
        [DataSourceProperty] public string StationAddressText => _text["StationAddress"];
        [DataSourceProperty] public string StationAddress
        {
            get => _stationAddress;
            set
            {
                _stationAddress = value ?? "";
                OnPropertyChanged(nameof(StationAddress));
                OnPropertyChanged(nameof(NameError));
                OnPropertyChanged(nameof(CanConfirm));
            }
        }

        [DataSourceProperty] public bool CanConfirm => !IsCreating || InputError() == null;
        [DataSourceProperty] public string NameError => string.IsNullOrWhiteSpace(PlaylistName) ? "" : InputError() ?? "";

        private string InputError()
        {
            if (_choosingCountry)
                return RadioDirectory.ValidCountry(PlaylistName.Trim().ToUpperInvariant()) ? null : _text["InvalidCountry"];
            if (_editingStation)
                return RadioStations.ValidName(PlaylistName.Trim()) && RadioStations.TryParse(StationAddress, out _)
                    ? null : _text["InvalidStation"];
            if (_dialogSong != null)
                return string.IsNullOrWhiteSpace(PlaylistName) || PlaylistName.Length > 160 ? _text["InvalidName"] : null;
            return ValidateCategory(PlaylistName);
        }
        [DataSourceProperty] public bool GameplayPaused { get; private set; }

        [DataSourceProperty]
        public string PlaylistName
        {
            get => _playlistName;
            set
            {
                if (_playlistName == value)
                    return;
                _playlistName = value ?? "";
                OnPropertyChanged(nameof(PlaylistName));
                if (_choosingCountry)
                    foreach (RadioRowVM row in Countries)
                        row.UpdateCurrent(_playlistName.Trim());
                OnPropertyChanged(nameof(NameError));
                OnPropertyChanged(nameof(CanConfirm));
            }
        }

        private string SelectedCategory => _category == 0 ? null : _categories[_category - 1];

        internal void SetGameplayPaused(bool paused)
        {
            if (GameplayPaused == paused)
                return;
            GameplayPaused = paused;
            OnPropertyChanged(nameof(GameplayPaused));
        }
        [DataSourceProperty] public string Title => _text["Title"];
        [DataSourceProperty] public string PreviousText => _text["Previous"];
        [DataSourceProperty] public string NextText => _text["Next"];
        [DataSourceProperty] public string ShuffleText => _text["Shuffle"];
        [DataSourceProperty] public string RepeatText => _text["Repeat"];
        [DataSourceProperty] public string CloseText => _text["Close"];
        [DataSourceProperty] public string FolderText => _text["OpenFolder"];
        [DataSourceProperty] public string RefreshText => _text["Refresh"];
        [DataSourceProperty] public string EmptyText => IsStationsSelected
            ? _text[ShowingCountry ? (CanScanCountry ? "NoStations" : "CountryScanning") : "NoSavedStations"]
            : _text["NoSongs"];
        [DataSourceProperty] public bool Playing => _audio.IsPlaying;
        [DataSourceProperty] public bool ShowPlay => !Playing;
        [DataSourceProperty] public string PlayText => _audio.IsPlaying ? _text["Pause"] : _text["Play"];
        [DataSourceProperty] public string VolumeText => $"{_text["Volume"]}  {Volume}%";
        [DataSourceProperty] public string CategoryText => ShowingCountry ? _text["Stations"] + " · " + _countryCode : SelectedCategory == null ? _text["Tracks"] : Trim(CategoryLabel(SelectedCategory), 30);
        [DataSourceProperty] public string SongText => _audio.IsConnecting ? _text["ConnectingAudio"] : _playbackError ? _text["Unreadable"] : Trim(_current?.Name ?? _text["NoSong"], 37);
        [DataSourceProperty] public bool Expanded => _storage.Expanded;
        [DataSourceProperty] public bool Collapsed => !Expanded;
        [DataSourceProperty] public bool IsEmpty => _visibleSongs.Count == 0;
        [DataSourceProperty] public bool HasSongs => !IsEmpty;
        [DataSourceProperty] public bool CanNavigate => _visibleSongs.Count > 0;
        [DataSourceProperty] public bool CanPlay => CanNavigate || _audio.IsPlaying || _audio.IsPaused;
        [DataSourceProperty] public bool Shuffle => _storage.Shuffle;
        [DataSourceProperty] public bool Repeat => _storage.Repeat;

        [DataSourceProperty]
        public int Volume
        {
            get => _storage.Volume;
            set
            {
                value = Math.Max(0, Math.Min(200, value));
                if (_storage.Volume == value)
                    return;

                _storage.Volume = value;
                _volumePending = true;
                SaveSoon();
                OnPropertyChanged(nameof(Volume));
                OnPropertyChanged(nameof(VolumeText));
            }
        }

        public void ExecuteToggle()
        {
            if (IsDialogOpen)
            {
                ExecuteCancelDialog();
                return;
            }
            _storage.Expanded = !Expanded;
            SaveSoon();
            OnPropertyChanged(nameof(Expanded));
            OnPropertyChanged(nameof(Collapsed));
            _updateInput();
        }

        public void ExecutePlayPause() => QueueAudio(() =>
        {
            if (_audio.IsPlaying && _current?.Station != null)
            {
                _audio.Close();
                UpdatePlayback();
            }
            else if (_audio.IsPlaying)
            {
                if (_audio.Pause())
                    UpdatePlayback();
                else
                    Move(1, false, true);
            }
            else if (_audio.IsPaused)
            {
                if (_audio.Resume())
                    UpdatePlayback();
                else
                    Move(1, false, true);
            }
            else
            {
                PlayCandidates(OrderedFrom(Math.Max(0, _visibleSongs.IndexOf(_current))));
            }
        });

        public void ExecuteNext() => QueueAudio(() => Move(1, false));
        public void ExecutePrevious() => QueueAudio(() => Move(-1, false));

        public void ExecuteShuffle()
        {
            _storage.Shuffle = !Shuffle;
            ResetShuffle();
            SaveSoon();
            OnPropertyChanged(nameof(Shuffle));
        }

        public void ExecuteRepeat()
        {
            _storage.Repeat = !Repeat;
            SaveSoon();
            OnPropertyChanged(nameof(Repeat));
        }

        public void ExecuteRefresh() => QueueAudio(RefreshLibrary);


        public void ExecuteOpenSettings()
        {
            if (IsDialogOpen)
                return;

            _choosingLanguage = true;
            Languages.Clear();
            Languages.Add(new RadioRowVM(_text["Automatic"], () => ChooseLanguage(AutoLanguage), AutoLanguage));
            foreach (var locale in RadioText.Choices)
                Languages.Add(new RadioRowVM(locale.Name, () => ChooseLanguage(locale.Id), locale.Id));
            foreach (RadioRowVM row in Languages)
                row.UpdateCurrent(_storage.Language);
            UpdateDialog();
        }

        public void ExecuteShowGameMusicHint() => SetGameMusicHint(IsChoosingLanguage);

        public void ExecuteHideGameMusicHint() => SetGameMusicHint(false);

        private void SetGameMusicHint(bool visible)
        {
            if (_showGameMusicHint == visible)
                return;
            _showGameMusicHint = visible;
            OnPropertyChanged(nameof(ShowGameMusicHint));
        }

        public void ExecuteToggleGameMusic()
        {
            if (!IsChoosingLanguage)
                return;
            _storage.MuteGameMusic = !_storage.MuteGameMusic;
            _gameMusicPending = true;
            SaveSoon();
            OnPropertyChanged(nameof(GameMusicEnabled));
            OnPropertyChanged(nameof(GameMusicText));
        }

        private void ChooseLanguage(string id)
        {
            _storage.Language = id;
            SaveSoon();
            ExecuteCancelDialog();
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            if (!_text.Select(_storage.Language, BannerlordConfig.Language))
                return;
            foreach (string property in LocalizedProperties)
                OnPropertyChanged(property);
            ScanLibrary(SelectedCategory);
            _storage.Log("Radio language: " + _text.LanguageId);
        }

        public void ExecuteCreatePlaylist()
        {
            if (IsDialogOpen)
                return;
            _creating = true;
            PlaylistName = "";
            UpdateDialog();
        }

        public void ExecuteDeletePlaylist()
        {
            if (IsDialogOpen || !IsFolderListSelected)
                return;
            _dialogCategory = SelectedCategory;
            UpdateDialog();
        }

        public void ExecuteChooseCountry()
        {
            if (IsDialogOpen || !IsStationsSelected || !CanScanCountry)
                return;
            _choosingCountry = true;
            Countries.Clear();
            foreach (var country in RadioCountryCodes.Choices(_text.LanguageId))
                Countries.Add(new RadioRowVM(country.Name + " = " + country.Code,
                    () => PlaylistName = country.Code, country.Code));
            PlaylistName = _countryCode ?? "TR";
            foreach (RadioRowVM row in Countries)
                row.UpdateCurrent(PlaylistName);
            UpdateDialog();
        }

        public void ExecuteSavedStations()
        {
            CancelCountryRequest();
            _countryResults = null;
            UpdateRows();
        }

        private void CancelCountryRequest()
        {
            _countryCancellation?.Cancel();
            _countryCancellation?.Dispose();
            if (_countryRequest != null)
                _ = _countryRequest.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            _countryCancellation = null;
            _countryRequest = null;
        }

        private void CompleteCountryRequest()
        {
            if (_countryRequest?.IsCompleted != true)
                return;
            var completed = _countryRequest;
            CancelCountryRequest();
            if (completed.Status == TaskStatus.RanToCompletion)
            {
                _countryResults = completed.Result.Select(station => new Song(StationsCategory, "", station.Name,
                    station.Address.AbsoluteUri, station: station.Address)).ToList();
                _storage.Log($"Radyo dizini: {_countryCode}, {_countryResults.Count} istasyon.");
            }
            else
            {
                _countryResults = null;
                _storage.Log("Radyo dizini: " + completed.Exception?.GetBaseException().Message);
                InformationManager.DisplayMessage(new InformationMessage(_text["CountryError"]));
            }
            UpdateRows();
        }

        private void SaveDirectoryStation(Song song)
        {
            if (IsDialogOpen)
                return;
            OpenStationEditor(null);
            PlaylistName = song.Name;
            StationAddress = song.Station.AbsoluteUri;
        }

        public void ExecuteAddStation()
        {
            if (!IsDialogOpen && IsStationsSelected)
                OpenStationEditor(null);
        }

        private void OpenStationEditor(Song song)
        {
            _dialogSong = song;
            _editingStation = true;
            PlaylistName = song?.Name ?? "";
            StationAddress = song?.Station.AbsoluteUri ?? "";
            UpdateDialog();
        }

        public void ExecutePasteLink()
        {
            string clipboard = (TaleWorlds.InputSystem.Input.GetClipboardText() ?? "").Trim();
            if (_editingStation)
                StationAddress = clipboard;
        }

        private void OpenSongDialog(Song song, bool delete)
        {
            if (IsDialogOpen || !_songs.Contains(song))
                return;
            if (!delete && song.Station != null)
            {
                OpenStationEditor(song);
                return;
            }
            _dialogSong = song;
            _deletingSong = delete;
            PlaylistName = delete ? "" : Trim(song.Name, 160);
            UpdateDialog();
        }

        public void ExecuteCancelDialog()
        {
            _creating = false;
            _editingStation = false;
            _choosingCountry = false;
            _deletingSong = false;
            _dialogSong = null;
            _choosingLanguage = false;
            SetGameMusicHint(false);
            _dialogCategory = null;
            UpdateDialog();
        }

        public void ExecuteConfirmDialog()
        {
            if ((!IsPlaylistDialogOpen && !IsChoosingCountry) || !CanConfirm)
                return;

            if (_choosingCountry)
            {
                _countryCode = PlaylistName.Trim().ToUpperInvariant();
                ExecuteCancelDialog();
                _countryResults = null;
                _countryCancellation = new CancellationTokenSource();
                _countryRequest = RadioDirectory.FindAsync(_countryCode, _countryCancellation.Token);
                UpdateRows();
                return;
            }

            if (_editingStation || _dialogSong?.Station != null)
            {
                Uri previous = _dialogSong?.Station;
                Uri address = null;
                if (_editingStation && !RadioStations.TryParse(StationAddress, out address))
                    return;
                string name = PlaylistName.Trim();
                ExecuteCancelDialog();
                QueueAudio(() =>
                {
                    try
                    {
                        _storage.Stations.Change(previous, name, address);
                        if (previous != null && previous == _current?.Station && previous != address)
                            _audio.Close();
                        ScanLibrary(StationsCategory);
                        UpdatePlayback();
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        _storage.Log("Radyo istasyonu kaydedilemedi: " + ex.Message);
                        InformationManager.DisplayMessage(new InformationMessage(_text["StationError"]));
                    }
                });
                return;
            }

            if (_dialogSong != null)
            {
                Song song = _dialogSong;
                bool delete = _deletingSong;
                string title = PlaylistName.Trim();
                ExecuteCancelDialog();
                if (delete)
                {
                    _storage.HiddenSongs.Add(song.Id);
                    if (song.Id.Equals(_storage.LastSong, StringComparison.OrdinalIgnoreCase))
                        _storage.LastSong = "";
                }
                else
                    _storage.SongNames[song.Id] = title;
                SaveSoon();
                ScanLibrary(SelectedCategory);
                UpdatePlayback();
                return;
            }

            string category = IsCreating ? PlaylistName.Trim() : _dialogCategory;
            bool create = IsCreating;
            ExecuteCancelDialog();
            QueueAudio(() =>
            {
                try
                {
                    if (create)
                    {
                        Directory.CreateDirectory(Path.Combine(_storage.SongsPath, category));
                        _storage.HiddenPlaylists.Remove(category);
                    }
                    else
                    {
                        // Removing the playlist leaves its audio available under All.
                        _storage.HiddenPlaylists.Add(category);
                    }

                    SaveSoon();
                    ScanLibrary(create ? category : null);
                    _storage.Log((create ? "Oynatma listesi oluşturuldu: " : "Oynatma listesi kaldırıldı: ") + category);
                }
                catch (Exception ex)
                {
                    _storage.Log("Oynatma listesi güncellenemedi: " + ex);
                    InformationManager.DisplayMessage(new InformationMessage(_text["PlaylistError"]));
                }
            });
        }

        private string ValidateCategory(string raw)
        {
            string name = raw.Trim();
            if (name.Length == 0 || name.Length > 48 || name.EndsWith(".", StringComparison.Ordinal)
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return _text["InvalidName"];

            string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (ReservedNames.Contains(device) || IsRemovedCategory(name) || IsLegacyLinkCategory(name))
                return _text["InvalidName"];

            return name.Equals(VanillaPlaylistName, StringComparison.OrdinalIgnoreCase)
                || _categories.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase) || CategoryLabel(x).Equals(name, StringComparison.OrdinalIgnoreCase))
                ? _text["DuplicateName"] : null;
        }

        private void UpdateDialog()
        {
            OnPropertyChanged(nameof(IsCreating));
            OnPropertyChanged(nameof(IsEditingStation));
            OnPropertyChanged(nameof(IsChoosingCountry));
            OnPropertyChanged(nameof(IsDeleting));
            OnPropertyChanged(nameof(IsDialogOpen));
            OnPropertyChanged(nameof(IsPlaylistDialogOpen));
            OnPropertyChanged(nameof(IsChoosingLanguage));
            OnPropertyChanged(nameof(NamePrompt));
            OnPropertyChanged(nameof(NameError));
            OnPropertyChanged(nameof(DialogTitle));
            OnPropertyChanged(nameof(DialogAction));
            OnPropertyChanged(nameof(DeleteQuestion));
            OnPropertyChanged(nameof(CanConfirm));
            _updateInput();
        }

        public void ExecuteOpenFolder()
        {
            try
            {
                if (!IsFolderListSelected)
                    return;
                string path = Path.Combine(_storage.SongsPath, SelectedCategory);
                if (Directory.Exists(path))
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex)
            {
                _storage.Log("Müzik klasörü açılamadı: " + ex);
            }
        }

        internal void Tick(bool poll)
        {
            if (poll && string.Equals(_storage.Language, AutoLanguage, StringComparison.OrdinalIgnoreCase))
                ApplyLanguage();

            Action action = Interlocked.Exchange(ref _audioAction, null);
            action?.Invoke();

            CompleteCountryRequest();

            if (_volumePending)
            {
                _volumePending = false;
                if (!_audio.SetVolume(Volume))
                    Move(1, false, true);
                _storage.Log($"Radyo ses düzeyi: {Volume}%.");
            }

            if (poll && _audio.IsPlaying)
            {
                bool connecting = _audio.IsConnecting;
                if (!_audio.PollPlaying(out bool failed))
                {
                    if (_current?.Station != null)
                    {
                        _audio.Close();
                        _playbackError = true;
                        InformationManager.DisplayMessage(new InformationMessage(_text["StationError"]));
                        UpdatePlayback();
                    }
                    else
                        Move(1, automatic: !failed, skipCurrent: failed);
                }
                else if (connecting && !_audio.IsConnecting)
                {
                    _storage.Log("Canlı radyo çalıyor: " + _current?.Name);
                    UpdatePlayback();
                }
            }

            if (action != null || poll || _gameMusicPending)
            {
                _gameMusicPending = false;
                _audio.SyncVanillaMusic();
            }

            FlushSettings(false);
        }

        internal void FlushSettings(bool force)
        {
            if (_saveAt == 0 || (!force && Stopwatch.GetTimestamp() < _saveAt))
                return;

            _saveAt = 0;
            _storage.Save();
        }

        internal void Stop()
        {
            Interlocked.Exchange(ref _audioAction, null);
            CancelCountryRequest();
            _audio.Close();
            _audio.SyncVanillaMusic(unloading: true);
            UpdatePlayback();
            FlushSettings(true);
        }

        private void QueueAudio(Action action) => Interlocked.Exchange(ref _audioAction, action);

        private void RefreshLibrary() => ScanLibrary(SelectedCategory);

        private void ScanLibrary(string filter, bool restoreVanillaSelection = false)
        {
            var categories = new List<string>();
            var songs = new List<Song>();
            try
            {
                Directory.CreateDirectory(_storage.SongsPath);
                foreach (string directory in Directory.GetDirectories(_storage.SongsPath))
                {
                    string category = Path.GetFileName(directory);
                    if (IsRemovedCategory(category))
                        continue;
                    if (!IsLegacyLinkCategory(category) && !_storage.HiddenPlaylists.Contains(category))
                        categories.Add(category);
                    try
                    {
                        foreach (string path in Directory.GetFiles(directory))
                        {
                            switch (Path.GetExtension(path).ToLowerInvariant())
                            {
                                case ".mp3": case ".wav": case ".aac": case ".ogg":
                                    songs.Add(new Song(category, path));
                                    break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _storage.Log("Kategori okunamadı: " + ex);
                    }
                }
            }
            catch (Exception ex)
            {
                _storage.Log("Müzik klasörü okunamadı: " + ex);
                return;
            }

            _categories = categories.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (Song song in songs)
                ApplySongName(song);
            _songs = songs.Where(x => !_storage.HiddenSongs.Contains(x.Id)).OrderBy(x => x.Category, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();

            var vanillaSongs = RadioVanillaLibrary.FindTracks(_storage.ModulePath, _text)
                .Select(track => new Song(VanillaCategory, track.Path, track.Name, track.Id)).ToList();
            foreach (Song song in vanillaSongs)
                ApplySongName(song);
            if (vanillaSongs.Count > 0)
            {
                _categories.Insert(0, VanillaCategory);
                _songs.AddRange(vanillaSongs.Where(x => !_storage.HiddenSongs.Contains(x.Id)));
            }
            _categories.Add(StationsCategory);
            try
            {
                _songs.AddRange(_storage.Stations.Read().Select(station =>
                    new Song(StationsCategory, "", station.Name, station.Address.AbsoluteUri, station: station.Address)).ToList());
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _storage.Log("Radyo istasyonları okunamadı: " + ex.Message);
            }
            _current = _songs.FirstOrDefault(x => x.Id.Equals(_storage.LastSong, StringComparison.OrdinalIgnoreCase))
                ?? _countryResults?.FirstOrDefault(x => x.Id.Equals(_storage.LastSong, StringComparison.OrdinalIgnoreCase));
            if (restoreVanillaSelection && _current?.Category == VanillaCategory)
                filter = VanillaCategory;
            _category = filter == null ? 0 : _categories.FindIndex(x => x.Equals(filter, StringComparison.OrdinalIgnoreCase)) + 1;
            if (_current == null)
                _audio.Close();

            _playbackError = false;
            UpdateCategories();
            UpdateRows();
            _storage.Log($"Müzik taraması: {_songs.Count} parça, {_categories.Count} kategori.");
        }

        private void ApplySongName(Song song)
        {
            if (_storage.SongNames.TryGetValue(song.Id, out string name))
                song.Name = name;
        }

        private void UpdateCategories()
        {
            Categories.Clear();
            Categories.Add(new RadioRowVM(_text["All"], () => SelectCategory(0), "0"));
            for (int i = 0; i < _categories.Count; i++)
            {
                int index = i + 1;
                Categories.Add(new RadioRowVM(Trim(CategoryLabel(_categories[i]), 25), () => SelectCategory(index), index.ToString()));
            }
        }

        private static bool IsRemovedCategory(string name) =>
            name.Equals("Pop", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Rock", StringComparison.OrdinalIgnoreCase);

        // Older installs can still see their saved entries under All.
        private static bool IsLegacyLinkCategory(string name) =>
            name.Equals(LegacyLinkCategory, StringComparison.OrdinalIgnoreCase);

        private string CategoryLabel(string category)
        {
            if (category == StationsCategory)
                return _text["Stations"];
            if (category == VanillaCategory)
                return _text["VanillaSongs"];
            if (category.Equals(_text["VanillaSongs"], StringComparison.OrdinalIgnoreCase))
                return category + _text["PlaylistFolderSuffix"];
            if (category.Equals("Klasik", StringComparison.OrdinalIgnoreCase))
                return _text["Classical"];
            return category;
        }

        private void SelectCategory(int index)
        {
            if (_editingStation || _choosingCountry)
                return;
            _category = index;
            UpdateRows();
        }

        private void UpdateRows()
        {
            bool fromDirectory = ShowingCountry;
            _visibleSongs = fromDirectory ? _countryResults ?? new List<Song>() : (SelectedCategory == null
                ? _songs.Where(x => x.Category != VanillaCategory && x.Category != StationsCategory)
                : _songs.Where(x => x.Category == SelectedCategory)).ToList();
            ResetShuffle();

            Rows.Clear();
            string previousCategory = null;
            foreach (Song song in _visibleSongs)
            {
                if (SelectedCategory == null && song.Category != previousCategory)
                {
                    Rows.Add(new RadioRowVM(Trim(CategoryLabel(song.Category), 40), null));
                    previousCategory = song.Category;
                }

                Rows.Add(new RadioRowVM(Trim(song.Name, 48), () => QueueAudio(() =>
                {
                    int index = _visibleSongs.IndexOf(song);
                    if (index >= 0)
                        PlayCandidates(OrderedFrom(index));
                }), song.Id,
                    fromDirectory ? (Action)(() => SaveDirectoryStation(song)) : () => OpenSongDialog(song, false),
                    fromDirectory ? null : (Action)(() => OpenSongDialog(song, true)), fromDirectory));
            }

            OnPropertyChanged(nameof(CategoryText));
            OnPropertyChanged(nameof(IsFolderListSelected));
            OnPropertyChanged(nameof(IsStationsSelected));
            OnPropertyChanged(nameof(ShowingCountry));
            OnPropertyChanged(nameof(CanScanCountry));
            OnPropertyChanged(nameof(CountryScanText));
            OnPropertyChanged(nameof(EmptyText));
            foreach (RadioRowVM category in Categories)
                category.UpdateCurrent(_category.ToString());
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasSongs));
            OnPropertyChanged(nameof(CanNavigate));
            UpdatePlayback();
        }

        private void Move(int direction, bool automatic, bool skipCurrent = false)
        {
            int currentIndex = _visibleSongs.IndexOf(_current);
            if (automatic && Repeat && currentIndex >= 0)
            {
                PlayCandidates(OrderedFrom(currentIndex));
                return;
            }

            if (Shuffle && !skipCurrent)
            {
                if (direction < 0 && _shuffleHistory.Count > 0)
                {
                    Song previous = _shuffleHistory.Pop();
                    if (_current != null && currentIndex >= 0 && !_shuffleRemaining.Contains(_current))
                        _shuffleRemaining.Add(_current);
                    PlayCandidates(OrderedFrom(_visibleSongs.IndexOf(previous)), remember: false);
                    return;
                }

                if (_shuffleRemaining.Count == 0)
                    _shuffleRemaining.AddRange(_visibleSongs.Where(x => x != _current));
                if (_shuffleRemaining.Count > 0)
                {
                    var choices = _shuffleRemaining.OrderBy(_ => _random.Next()).ToList();
                    PlayCandidates(choices.Concat(_visibleSongs.Except(choices)));
                    return;
                }
            }

            int index = currentIndex >= 0 ? currentIndex + direction : (direction < 0 ? _visibleSongs.Count - 1 : 0);
            var candidates = OrderedFrom(index, direction);
            PlayCandidates(skipCurrent ? candidates.Where(x => x != _current) : candidates);
        }

        private IEnumerable<Song> OrderedFrom(int index, int direction = 1)
        {
            int count = _visibleSongs.Count;
            for (int i = 0; i < count; i++)
                yield return _visibleSongs[(index + i * direction + count) % count];
        }

        private void PlayCandidates(IEnumerable<Song> candidates, bool remember = true)
        {
            _audio.Close();
            foreach (Song song in candidates)
            {
                _shuffleRemaining.Remove(song);
                if (song.Station != null)
                {
                    if (_audio.PlayStation(song.Station))
                        MarkPlaying(song, remember);
                    else
                    {
                        _playbackError = true;
                        InformationManager.DisplayMessage(new InformationMessage(_text["StationError"]));
                        UpdatePlayback();
                    }
                    return;
                }

                if (_audio.Play(song.Path))
                {
                    MarkPlaying(song, remember);
                    return;
                }
            }

            _playbackError = CanNavigate;
            UpdatePlayback();
        }

        private void MarkPlaying(Song song, bool remember)
        {
            Song previous = _current;
            if (Shuffle && remember && previous != null && song != previous && _visibleSongs.Contains(previous))
                _shuffleHistory.Push(previous);
            _gameMusicPending = true;
            _current = song;
            _storage.LastSong = song.Id;
            _playbackError = false;
            SaveSoon();
            UpdatePlayback();
        }

        private void UpdatePlayback()
        {
            OnPropertyChanged(nameof(SongText));
            OnPropertyChanged(nameof(PlayText));
            OnPropertyChanged(nameof(Playing));
            OnPropertyChanged(nameof(ShowPlay));
            OnPropertyChanged(nameof(CanPlay));
            foreach (RadioRowVM row in Rows)
                row.UpdateCurrent(_current?.Id);
        }

        private void ResetShuffle()
        {
            _shuffleRemaining.Clear();
            _shuffleRemaining.AddRange(_visibleSongs.Where(x => x != _current));
            _shuffleHistory.Clear();
        }

        private void SaveSoon() => _saveAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 2;

        private static string Trim(string text, int limit) =>
            text.Length > limit ? text.Substring(0, limit - 1) + "…" : text;

        private sealed class Song
        {
            internal Song(string category, string path, string name = null, string id = null, Uri station = null)
            {
                Category = category;
                Station = station;
                Path = path;
                Name = name ?? System.IO.Path.GetFileNameWithoutExtension(path);
                Id = category + "/" + (id ?? System.IO.Path.GetFileName(path));
            }

            internal string Category { get; }
            internal string Path { get; }
            internal string Name { get; set; }
            internal Uri Station { get; }
            internal string Id { get; }
        }
    }

    public sealed class RadioRowVM : ViewModel
    {
        private readonly Action _play;
        private readonly string _id;
        private readonly Action _rename;
        private readonly Action _remove;
        private bool _current;

        internal RadioRowVM(string text, Action play, string id = null, Action rename = null, Action remove = null, bool isDirectoryResult = false)
        {
            Text = text;
            _play = play;
            _id = id;
            _rename = rename;
            _remove = remove;
            EditGlyph = isDirectoryResult ? "+" : "✎";
        }

        [DataSourceProperty] public string Text { get; }
        [DataSourceProperty] public bool IsHeading => _play == null;
        [DataSourceProperty] public bool IsSong => !IsHeading;
        [DataSourceProperty] public bool IsCurrent => _current;

        [DataSourceProperty] public bool CanEdit => _rename != null;
        [DataSourceProperty] public bool CanRemove => _remove != null;
        [DataSourceProperty] public string EditGlyph { get; }

        public void ExecuteRename() => _rename?.Invoke();
        public void ExecuteRemove() => _remove?.Invoke();
        public void ExecutePlay() => _play?.Invoke();

        internal void UpdateCurrent(string id)
        {
            bool current = _id != null && _id.Equals(id, StringComparison.OrdinalIgnoreCase);
            if (_current == current)
                return;

            _current = current;
            OnPropertyChanged(nameof(IsCurrent));
        }
    }
}
