using System.Security;

namespace GosTek.Views;

internal static class DocumentPicker
{
    private const int LocalChoice = 10;

    internal static readonly FilePickerFileType WordFiles = new(
        new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"],
            [DevicePlatform.WinUI] = [".docx"],
        });

    internal static readonly FilePickerFileType PackageFiles = new(
        new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = ["application/zip", "application/x-zip-compressed", "application/octet-stream", "*/*"],
            [DevicePlatform.WinUI] = [".zip"],
        });

    internal static readonly FilePickerFileType TemplateOrPackageFiles = new(
        new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = ["application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/zip", "application/x-zip-compressed", "application/octet-stream", "*/*"],
            [DevicePlatform.WinUI] = [".docx", ".zip"],
        });

    internal static async Task<FileResult?> PickFileAsync(string title, FilePickerFileType fileTypes)
    {
#if WINDOWS
        var filters = ResolveWindowsFilters(fileTypes);
        if (filters is not null)
        {
            var picked = await Platforms.Windows.WindowsFilePicker.PickFileAsync(title, filters);
            if (picked.Handled)
                return picked.File;
        }
#endif
        return await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title, FileTypes = fileTypes });
    }

#if WINDOWS
    internal static IReadOnlyList<(string Name, string Pattern)>? ResolveWindowsFilters(FilePickerFileType fileTypes)
    {
        if (ReferenceEquals(fileTypes, PackageFiles))
        {
            return
            [
                ("Пакеты ZIP (*.zip)", "*.zip"),
                ("Все файлы (*.*)", "*.*")
            ];
        }

        if (ReferenceEquals(fileTypes, TemplateOrPackageFiles))
        {
            return
            [
                ("Все поддерживаемые (*.docx; *.zip)", "*.docx;*.zip"),
                ("Документы Word (*.docx)", "*.docx"),
                ("Пакеты ZIP (*.zip)", "*.zip"),
                ("Все файлы (*.*)", "*.*")
            ];
        }

        if (ReferenceEquals(fileTypes, WordFiles))
        {
            return
            [
                ("Документы Word (*.docx)", "*.docx"),
                ("Все файлы (*.*)", "*.*")
            ];
        }

        return null;
    }
#endif

    internal static async Task<string?> PickFolderAsync(string title, string? initialPath = null)
    {
        using var browser = new FolderBrowser();
        var choice = await Dialogs.PanelAsync(title, close => browser.CreateView(close, initialPath), new DialogButton("Отмена"));
        return choice == LocalChoice ? browser.SelectedPath : null;
    }

    private sealed record Place(string Name, string Path, bool ListSubfolders = true);

    private sealed class FolderBrowser : IDisposable
    {
        private readonly bool _android = OperatingSystem.IsAndroid();
        private readonly CancellationTokenSource _lifetime = new();
        private readonly Label _location = new() { FontSize = 14, LineBreakMode = LineBreakMode.TailTruncation };
        private readonly Label _status = new() { FontSize = 14, IsVisible = false };
        private readonly CollectionView _items = new()
        {
            HeightRequest = 184,
            SelectionMode = SelectionMode.None,
            ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 4 },
        };
        private readonly Button _up = new() { Text = "На уровень выше", MinimumHeightRequest = 44 };
        private readonly Button _choose = new() { Text = "Выбрать эту папку", MinimumHeightRequest = 44 };
        private readonly Entry _address = new() { Placeholder = "Путь к папке", ReturnType = ReturnType.Go };
        private readonly Entry _newFolder = new() { Placeholder = "Название папки", ReturnType = ReturnType.Done, IsVisible = false };
        private readonly Button _createFolder = new() { Text = "Создать папку", MinimumHeightRequest = 44 };
        private Action<int> _close = null!;
        private Place? _current;
        private Place? _androidRoot;
        private int _revision;

        internal string? SelectedPath { get; private set; }

        internal View CreateView(Action<int> close, string? initialPath)
        {
            _close = close;
            _location.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            _choose.SetDynamicResource(Button.BackgroundColorProperty, "ActionBg");
            _choose.SetDynamicResource(Button.TextColorProperty, "ActionText");
            _up.Clicked += async (_, _) => await GoUpAsync();
            _choose.Clicked += (_, _) => Choose(_current);
            _items.ItemTemplate = new DataTemplate(CreateRow);

            var places = new Button { Text = "Расположения", MinimumHeightRequest = 44 };
            places.Clicked += async (_, _) => await NavigateAsync(null);
            var navigation = CreateTwoColumnRow(places, _up);
            var body = new VerticalStackLayout { Spacing = 8, Children = { navigation } };
            if (_android)
            {
                body.Add(_location);
            }
            else
            {
                var go = new Button { Text = "Перейти", MinimumHeightRequest = 44 };
                _address.Completed += async (_, _) => await NavigateAddressAsync();
                go.Clicked += async (_, _) => await NavigateAddressAsync();
                SemanticProperties.SetDescription(_address, "Путь к папке");
                body.Add(CreateTwoColumnRow(_address, go, GridLength.Star, GridLength.Auto));
            }

            body.Add(_items);
            body.Add(_status);

            _createFolder.Clicked += async (_, _) => await CreateFolderAsync();
            _newFolder.Completed += async (_, _) => await CreateFolderAsync();
            SemanticProperties.SetDescription(_newFolder, "Название новой папки");
            body.Add(_newFolder);
            body.Add(CreateTwoColumnRow(_createFolder, _choose));

            _up.IsEnabled = _createFolder.IsEnabled = _choose.IsEnabled = false;
            var start = initialPath ?? (_android ? null : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            body.Loaded += OnLoaded;
            return body;

            async void OnLoaded(object? sender, EventArgs e)
            {
                body.Loaded -= OnLoaded;
                await NavigateAsync(string.IsNullOrEmpty(start) ? null : new Place(Path.GetFileName(start), start),
                    returnToPlacesOnError: true);
            }
        }

        private View CreateRow()
        {
            var action = new Button
            {
                MinimumHeightRequest = 44,
                Padding = new Thickness(12, 4),
                FontSize = 14,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            action.BindingContextChanged += (_, _) =>
            {
                if (action.BindingContext is not Place place)
                    return;

                action.Text = $"{place.Name} ›";
                SemanticProperties.SetDescription(action, $"Папка {place.Name}");
            };
            action.Clicked += async (_, _) =>
            {
                if (action.BindingContext is not Place place)
                    return;

                if (_android && _current is null)
                    _androidRoot = place;
                await NavigateAsync(place);
            };
            return action;
        }

        private async Task NavigateAddressAsync()
        {
            var input = _address.Text?.Trim().Trim('"');
            if (string.IsNullOrEmpty(input))
            {
                await NavigateAsync(null);
                return;
            }

            if (!Path.IsPathFullyQualified(input))
            {
                ShowStatus("Введите полный путь к папке.", error: true);
                return;
            }

            await NavigateAsync(new Place(Path.GetFileName(input), input));
        }

        private Task GoUpAsync()
        {
            if (_current is not { } current)
                return Task.CompletedTask;
            if (current.Path == _androidRoot?.Path)
                return NavigateAsync(null);

            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(current.Path));
            return NavigateAsync(parent is null ? null : new Place(Path.GetFileName(parent), parent));
        }

        private async Task NavigateAsync(Place? destination, bool returnToPlacesOnError = false)
        {
            var token = _lifetime.Token;
            var revision = ++_revision;
            _items.ItemsSource = null;
            _choose.IsEnabled = _createFolder.IsEnabled = false;
            _newFolder.IsVisible = false;
            _newFolder.Text = null;
            ShowStatus("Загрузка…");

            try
            {
                var listing = await Task.Run(() => ReadListing(destination, token), token);
                if (token.IsCancellationRequested || revision != _revision)
                    return;

                _current = listing.Location;
                _up.IsEnabled = _choose.IsEnabled = _createFolder.IsEnabled = _current is not null;
                _location.Text = _current?.Name ?? "Расположения";
                _address.Text = _current?.Path;
                _items.ItemsSource = listing.Entries;
                if (listing.Entries.Length > 0)
                    _items.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
                ShowStatus(listing.Entries.Length == 0 ? "В этой папке нет вложенных папок." : null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (IsFileAccessError(ex))
            {
                if (token.IsCancellationRequested || revision != _revision)
                    return;

                if (returnToPlacesOnError)
                {
                    await NavigateAsync(null);
                    return;
                }

                _current = destination;
                _up.IsEnabled = destination is not null;
                _location.Text = destination?.Name ?? "Расположения";
                _address.Text = destination?.Path;
                ShowStatus(AccessError(ex), error: true);
            }
        }

        private (Place? Location, Place[] Entries) ReadListing(Place? destination, CancellationToken token)
        {
            if (destination is null)
                return (null, ListPlaces(token));

            var path = Path.GetFullPath(destination.Path);
            var entries = new List<Place>();
            foreach (var item in new DirectoryInfo(path).EnumerateDirectories())
            {
                token.ThrowIfCancellationRequested();
                var attributes = item.Attributes;
                if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    continue;

                if (!destination.ListSubfolders || (_android && (attributes & FileAttributes.ReparsePoint) != 0))
                    continue;

                entries.Add(new Place(item.Name, item.FullName));
            }

            return (destination with { Path = path }, entries.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray());
        }

        private Place[] ListPlaces(CancellationToken token)
        {
            if (_android)
            {
                return [new("Шаблоны ГосТек", SettingsService.TemplatesFolder),
                        new("Документы сканера", FileSystem.AppDataDirectory, ListSubfolders: false)];
            }

            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Place[] shortcuts =
            [
                new("Документы", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                new("Загрузки", Path.Combine(profile, "Downloads")),
                new("Рабочий стол", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
                new("Изображения", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
                new("Папка сохранения ГосТек", SettingsService.SaveFolder),
            ];
            return shortcuts.Concat(DriveInfo.GetDrives().Select(drive => new Place(drive.Name, drive.RootDirectory.FullName)))
                .Where(place =>
                {
                    token.ThrowIfCancellationRequested();
                    return place.Path.Length > 0;
                })
                .DistinctBy(place => place.Path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private async Task CreateFolderAsync()
        {
            if (_current is not { } parent || !_createFolder.IsEnabled)
                return;
            if (!_newFolder.IsVisible)
            {
                _newFolder.IsVisible = true;
                _newFolder.Focus();
                return;
            }

            var name = _newFolder.Text?.Trim() ?? "";
            if (name.Length == 0 || name is "." or ".." || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                ShowStatus("Введите допустимое название папки.", error: true);
                return;
            }

            var token = _lifetime.Token;
            var revision = _revision;
            var path = Path.Combine(parent.Path, name);
            _createFolder.IsEnabled = false;
            try
            {
                await Task.Run(() => Directory.CreateDirectory(path), token);
                if (!token.IsCancellationRequested && revision == _revision)
                    await NavigateAsync(new Place(name, path));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (IsFileAccessError(ex))
            {
                if (!token.IsCancellationRequested && revision == _revision)
                {
                    _createFolder.IsEnabled = true;
                    ShowStatus("Не удалось создать папку. Проверьте название и права доступа.", error: true);
                }
            }
        }

        private void Choose(Place? place)
        {
            if (place is null || SelectedPath is not null)
                return;

            SelectedPath = place.Path;
            _close(LocalChoice);
        }

        private void ShowStatus(string? text, bool error = false)
        {
            _status.SetDynamicResource(Label.TextColorProperty, error ? "BadColor" : "TextSecondary");
            _status.Text = text;
            _status.IsVisible = text is not null;
        }

        private static bool IsFileAccessError(Exception ex) =>
            ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;

        private static string AccessError(Exception ex) => ex switch
        {
            DirectoryNotFoundException or DriveNotFoundException => "Папка недоступна или её больше нет.",
            UnauthorizedAccessException or SecurityException => "Нет доступа к этой папке.",
            _ => "Не удалось открыть папку. Проверьте путь и доступ к диску.",
        };

        private static Grid CreateTwoColumnRow(View first, View second, GridLength? left = null, GridLength? right = null)
        {
            var grid = new Grid { ColumnDefinitions = { new(left ?? GridLength.Star), new(right ?? GridLength.Star) }, ColumnSpacing = 8 };
            grid.Add(first);
            grid.Add(second, 1);
            return grid;
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
