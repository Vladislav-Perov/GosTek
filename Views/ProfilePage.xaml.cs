/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Экран редактирования реквизитов организации и гражданина с динамической валидацией и пользовательскими полями
 * СОДЕРЖИМОЕ: ProfilePage
 * ЗАВИСИМОСТИ: GosTek.Views.ProfileRules, GosTek.Views.ProfileStorage
 * ==============================================================================
 */
using GosTek.Services;
using GosTek.Views.Controls;

namespace GosTek.Views;

public partial class ProfilePage : ContentPage
{
    // Описание поля формы: поля создаются из этой таблицы
    private sealed record FieldSpec(
        ProfileField Field,
        string Label,
        string Placeholder,
        Keyboard Keyboard,
        int MaxLength = int.MaxValue);

    private static readonly string[] StandardAdditionalFields = ["Город", "Учебное заведение", "Группа"];

    // Порядок полей соответствует порядку разделов на экране.
    private static readonly FieldSpec[] Specs =
    {
        new(ProfileField.FullName, "ФИО",               "Фамилия Имя Отчество",         Keyboard.Text),
        new(ProfileField.Passport, "Паспорт",           "Серия и номер",                Keyboard.Text,      MaxLength: 12),
        new(ProfileField.Phone,    "Телефон",           "+375 29 000-00-00",            Keyboard.Telephone, MaxLength: 20),
        new(ProfileField.OrgName,  "Наименование",      "Например, ИП Иванов И. И.",    Keyboard.Text),
        new(ProfileField.Unp,      "УНП",               "9 цифр",                       Keyboard.Numeric,   MaxLength: 9),
        new(ProfileField.Address,  "Юридический адрес", "Город, улица, дом, квартира",  Keyboard.Text),
        new(ProfileField.Account, "Расчётный счёт",    "Введите номер счёта",          Keyboard.Text,      MaxLength: 34),
    };

    // Поле на экране: поле ввода, рамка вокруг него и красная подпись с ошибкой
    private sealed record FieldUi(ProfileField Field, Entry Entry, Border Box, Label Error);
    private sealed record CustomFieldUi(string Name, Entry Entry);

    private readonly List<FieldUi> _fields = new();
    private readonly List<CustomFieldUi> _customFields = new();
    private List<ProfileEntry> _profiles = new();
    private string _activeProfileId = "";

    // Снимок формы на момент загрузки/сохранения: по нему видно несохранённые правки
    private string _baseline = "";
    private bool _leaving;
    private bool _isUpdatingFields;
    private readonly List<(View Section, Button Wide, Button Compact)> _links = new();
    private View? _activeSection;

    private void UpdateSection()
    {
        if (_links.Count == 0 || ProfileScroll.Height <= 0) return;
        double offset = ProfileScroll.ScrollY;
        var current = offset > 0 && offset + ProfileScroll.Height >= ProfileScroll.ContentSize.Height - 2
            ? _links[^1].Section
            : _links.LastOrDefault(item => item.Section.Y <= offset + 24).Section ?? _links[0].Section;
        if (current == _activeSection) return;
        _activeSection = current;
        foreach (var (section, wide, compact) in _links)
        {
            bool active = section == current;
            foreach (var link in new[] { wide, compact })
            {
                link.SetDynamicResource(Button.BorderColorProperty, active ? "ActionBg" : "CardStroke");
                link.SetDynamicResource(Button.TextColorProperty, active ? "BrandGreen" : "TextPrimary");
            }
        }
    }
    private bool _switchingProfile;

    private void OnProfileSizeChanged(object? sender, EventArgs e)
    {
        bool wide = DeviceInfo.Platform == DevicePlatform.WinUI && Width >= 780;
        bool sidebar = wide && Height >= 515;
        if (ProfileLayout is null || ProfileActions is null)
            return;

        Grid.SetColumnSpan(ProfileChips, wide ? 1 : 2);
        Grid.SetRow(ProfileActions, wide ? 0 : 1);
        Grid.SetColumn(ProfileActions, wide ? 1 : 0);
        Grid.SetColumnSpan(ProfileActions, wide ? 1 : 2);
        ProfileLayout.ColumnDefinitions[0].Width = sidebar ? new GridLength(216) : new GridLength(0);
        WideNavigation.IsVisible = sidebar;
        CompactNavigation.IsVisible = !sidebar;
    }

    private string Snapshot() =>
        string.Join("\u001f", _fields.Select(f => f.Entry.Text ?? "")) + "\u001e" +
        string.Join("\u001f", _customFields.Select(c => $"{c.Name}:{c.Entry.Text}"));

    private bool HasUnsaved => Snapshot() != _baseline;

    public ProfilePage()
    {
        InitializeComponent();

        foreach (var spec in Specs)
        {
            var host = spec.Field switch
            {
                ProfileField.FullName or ProfileField.Passport => PersonalFields,
                ProfileField.Phone => ContactFields,
                ProfileField.Account => BankFields,
                _ => OrganizationFields,
            };
            host.Children.Add(CreateField(spec));
        }

        AddSectionLink("Личные данные", PersonalSection);
        AddSectionLink("Контакты", ContactSection);
        AddSectionLink("Организация", OrganizationSection);
        AddSectionLink("Банк", BankSection);
        AddSectionLink("Дополнительные", CustomSection);

        GosTek.Controls.ScrollEdges.Attach(ProfileLayout, ProfileScroll);
        ProfileScroll.Scrolled += (_, _) => UpdateSection();
        ProfileScroll.SizeChanged += (_, _) => UpdateSection();
        ProfileChips.SelectionChanged += OnProfileChipSelected;

        // Проверка и прогресс пересчитываются при вводе; Enter переводит на следующее поле
        for (int i = 0; i < _fields.Count; i++) {
            var field = _fields[i];

            field.Entry.TextChanged += (_, _) => {
                if (_isUpdatingFields)
                    return;

                if (field.Field == ProfileField.FullName)
                {
                    var text = field.Entry.Text;
                    var titleCased = SmartInputHelper.ToTitleCase(text);
                    if (text != titleCased)
                    {
                        int cursor = field.Entry.CursorPosition;
                        _isUpdatingFields = true;
                        field.Entry.Text = titleCased;
                        field.Entry.CursorPosition = Math.Min(cursor, titleCased.Length);
                        _isUpdatingFields = false;
                    }
                }

                ProfileRules.ForgetAccepted(field.Field);
                ApplyValidation(field);
                UpdateIgnoreUi();
                UpdateProgress(animated: true);
            };

            if (i + 1 < _fields.Count) {
                var next = _fields[i + 1].Entry;
                field.Entry.ReturnType = ReturnType.Next;
                field.Entry.Completed += (_, _) => next.Focus();
            } else {
                field.Entry.ReturnType = ReturnType.Done;
            }
        }

        _baseline = Snapshot();
    }

    private void AddSectionLink(string title, View section)
    {
        var wideLink = new Button { Text = title, FontSize = 14 };
        var compactLink = new Button { Text = title, FontSize = 13,
            MinimumHeightRequest = DeviceInfo.Platform == DevicePlatform.Android ? 48 : 44, Padding = new Thickness(8, 8) };
        foreach (var link in new[] { wideLink, compactLink })
        {
            link.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
            link.SetDynamicResource(VisualElement.BackgroundColorProperty, "SecondaryAction");
            link.SetDynamicResource(Button.BorderColorProperty, "CardStroke");
            link.SetDynamicResource(Button.CornerRadiusProperty, "ButtonCornerRadius");
        }
        _links.Add((section, wideLink, compactLink));
        wideLink.Clicked += ScrollToSection;
        compactLink.Clicked += ScrollToSection;
        WideSectionLinks.Children.Add(wideLink);
        CompactSectionLinks.Children.Add(compactLink);

        async void ScrollToSection(object? sender, EventArgs e)
        {
            HapticHelper.Click();
            await ProfileScroll.ScrollToAsync(0, Math.Max(0, section.Y - 16), animated: true);
        }
    }

    // Подпись, рамка с полем ввода и скрытая красная подпись для текста ошибки
    private VerticalStackLayout CreateField(FieldSpec spec)
    {
        var label = new Label { Text = spec.Label, StyleClass = new[] { "FieldLabel" }, HorizontalOptions = LayoutOptions.Fill };

        var entry = new Entry
        {
            Placeholder = spec.Placeholder,
            Keyboard = spec.Keyboard,
            MaxLength = spec.MaxLength,
            StyleClass = new[] { "FieldEntry" },
            HorizontalOptions = LayoutOptions.Fill,
        };
        SemanticProperties.SetDescription(entry, spec.Label);

        var box = new Border { Content = entry, StyleClass = new[] { "FieldBox" }, HorizontalOptions = LayoutOptions.Fill };

        var error = new Label
        {
            FontSize = 12,
            IsVisible = false,
            LineBreakMode = LineBreakMode.WordWrap,
            HorizontalOptions = LayoutOptions.Fill,
        };
        error.SetDynamicResource(Label.TextColorProperty, "BadColor");

        _fields.Add(new FieldUi(spec.Field, entry, box, error));

        var stack = new VerticalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Fill };
        stack.Children.Add(label);
        stack.Children.Add(box);
        stack.Children.Add(error);
        return stack;
    }

    // Создание строки для пользовательского динамического поля (CustomField)
    private View CreateCustomFieldUi(string fieldName, string? initialValue, bool removable = true)
    {
        var label = new Label
        {
            Text = fieldName,
            StyleClass = new[] { "FieldLabel" },
            VerticalOptions = LayoutOptions.Center,
        };

        var deleteBtn = new Button
        {
            Text = "Удалить",
            IsVisible = removable,
            FontSize = 13,
            Padding = new Thickness(10, 4),
            VerticalOptions = LayoutOptions.Center,
        };
        SemanticProperties.SetDescription(deleteBtn, $"Удалить поле «{fieldName}»");

        var headerGrid = new Grid
        {
            HorizontalOptions = LayoutOptions.Fill,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 8,
        };
        headerGrid.Children.Add(label);
        Grid.SetColumn(label, 0);
        headerGrid.Children.Add(deleteBtn);
        Grid.SetColumn(deleteBtn, 1);

        bool isDate = SmartInputHelper.IsDateField(fieldName);
        var entry = new Entry
        {
            Placeholder = isDate ? "ДД.ММ.ГГГГ" : $"Значение для «{fieldName}»",
            Text = initialValue ?? "",
            Keyboard = isDate ? Keyboard.Numeric : Keyboard.Text,
            MaxLength = isDate ? 10 : int.MaxValue,
            StyleClass = new[] { "FieldEntry" },
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
        };
        SemanticProperties.SetDescription(entry, fieldName);

        if (isDate)
        {
            string prevCustomDate = entry.Text ?? "";
            bool isFormattingCustom = false;
            entry.TextChanged += (s, e) =>
            {
                if (isFormattingCustom) return;
                isFormattingCustom = true;
                try
                {
                    string formatted = SmartInputHelper.ApplyDateMask(e.NewTextValue, prevCustomDate);
                    if (formatted != e.NewTextValue)
                    {
                        int cursor = entry.CursorPosition;
                        entry.Text = formatted;
                        entry.CursorPosition = Math.Min(cursor + (formatted.Length - (e.NewTextValue?.Length ?? 0)), formatted.Length);
                    }
                    prevCustomDate = formatted;
                }
                finally
                {
                    isFormattingCustom = false;
                }
            };
        }

        entry.TextChanged += (_, _) =>
        {
            if (!_isUpdatingFields)
                UpdateProgress(animated: true);
        };

        var box = new Border
        {
            StyleClass = new[] { "FieldBox" },
            HorizontalOptions = LayoutOptions.Fill,
        };

        if (isDate)
        {
            var calendarButton = new Button
            {
                Text = "Календарь",
                FontSize = 13,
                Padding = new Thickness(10, 4),
                VerticalOptions = LayoutOptions.Center,
            };
            SemanticProperties.SetDescription(calendarButton, $"Выбрать дату для поля «{fieldName}»");

            calendarButton.Clicked += async (_, _) =>
            {
                HapticHelper.Click();
                entry.Unfocus();
                if (await DateInputField.PickDateAsync(entry.Text) is { } selectedDate)
                    entry.Text = selectedDate;
            };

            var dateInput = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                },
                ColumnSpacing = 8,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center,
                Children = { entry, calendarButton },
            };
            Grid.SetColumn(calendarButton, 1);

            box.Content = dateInput;
        }
        else
        {
            box.Content = entry;
        }

        var stack = new VerticalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Fill };
        stack.Children.Add(headerGrid);
        stack.Children.Add(box);

        var customUi = new CustomFieldUi(fieldName, entry);
        _customFields.Add(customUi);

        deleteBtn.Clicked += (_, _) =>
        {
            HapticHelper.Click();
            _customFields.Remove(customUi);
            CustomFieldsHost.Children.Remove(stack);
            UpdateProgress(animated: true);
        };

        return stack;
    }

    private async void OnAddCustomFieldTapped(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        var name = await Dialogs.PromptAsync(
            "Новое поле профиля",
            "Введите название, например «Должность» или «Номер договора».",
            "Добавить",
            "Отмена",
            placeholder: "Название поля",
            maxLength: 60);

        if (string.IsNullOrWhiteSpace(name))
            return;

        name = name.Trim();

        if (Specs.Any(s => string.Equals(s.Label, name, StringComparison.OrdinalIgnoreCase)) ||
            _customFields.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            await Dialogs.AlertAsync("Поле уже существует", $"Поле с названием «{name}» уже есть в профиле.", DialogKind.Warning);
            return;
        }

        var view = CreateCustomFieldUi(name, "");
        CustomFieldsHost.Children.Add(view);
        Toast.Show($"Поле «{name}» добавлено", "plus");

        await ProfileScroll.ScrollToAsync(view, ScrollToPosition.Center, animated: false);
        _customFields.LastOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal))?.Entry.Focus();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (Shell.Current is { } shell)
            shell.Navigating += OnShellNavigating;

        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SettingsOverlay.Dismiss();

        if (Shell.Current is { } shell)
            shell.Navigating -= OnShellNavigating;
    }

    // ===== Выход с несохранёнными данными =====
    private async Task<bool> AskLeaveAsync()
    {
        var choice = await Dialogs.ChoiceAsync(
            "Есть несохранённые данные", "Сохранить изменения, прежде чем выйти?", DialogKind.Question,
            new DialogButton("Сохранить и выйти", DialogButtonStyle.Primary),
            new DialogButton("Выйти без сохранения", DialogButtonStyle.DangerOutline),
            new DialogButton("Остаться"));

        if (choice == 0)
            return await TrySaveAsync(silent: true);

        return choice == 1;   // 2 или закрытие окна: остаёмся
    }

    private async void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (_leaving || !e.CanCancel || !HasUnsaved)
            return;

        if (e.Target?.Location.OriginalString.Contains("ProfilePage") == true)
            return;

        var deferral = e.GetDeferral();
        try {
            if (!await AskLeaveAsync())
                e.Cancel();
        } finally {
            deferral.Complete();
        }
    }

    // «Назад» на Android
    protected override bool OnBackButtonPressed()
    {
        if (!HasUnsaved)
            return base.OnBackButtonPressed();

        _ = BackAsync();
        return true;
    }

    private async Task BackAsync()
    {
        if (!await AskLeaveAsync())
            return;

        _leaving = true;
        try { await Shell.Current.GoToAsync("//MainPage"); }
        finally { _leaving = false; }
    }

    // ===== «Игнорировать ошибки» =====
    // Галочка видна только при ошибках; при её включении кнопка меняет подпись,
    // а перед сохранением спрашиваем подтверждение
    private void UpdateIgnoreUi()
    {
        bool hasErrors = _fields.Any(f => f.Error.IsVisible);

        IgnoreRow.IsVisible = hasErrors;
        if (!hasErrors)
            IgnoreCheck.IsChecked = false;

        SaveLabel.Text = IgnoreCheck.IsChecked ? "Сохранить с ошибками" : "Сохранить профиль";
    }

    private void OnIgnoreChanged(object? sender, CheckedChangedEventArgs e) => UpdateIgnoreUi();

    private void OnIgnoreLabelTapped(object? sender, TappedEventArgs e) => IgnoreCheck.IsChecked = !IgnoreCheck.IsChecked;

    // ===== Загрузка =====
    private async Task LoadAsync()
    {
        var (profiles, activeId, status) = await ProfileStorage.LoadAllAsync();
        _profiles = profiles.ToList();
        _activeProfileId = activeId;
        var activeEntry = _profiles.FirstOrDefault(p => p.Id == activeId) ?? _profiles[0];
        var profile = activeEntry.Data;

        RefreshProfileChips();

        _isUpdatingFields = true;
        try {
            foreach (var f in _fields)
                f.Entry.Text = ProfileRules.Get(profile, f.Field);

            _customFields.Clear();
            CustomFieldsHost.Children.Clear();
            foreach (string fieldName in StandardAdditionalFields)
            {
                var saved = profile.CustomFields.FirstOrDefault(field =>
                    StringComparer.OrdinalIgnoreCase.Equals(field.Key, fieldName));
                CustomFieldsHost.Children.Add(CreateCustomFieldUi(saved.Key ?? fieldName, saved.Value, removable: false));
            }

            foreach (var (name, value) in profile.CustomFields)
            {
                if (!StandardAdditionalFields.Contains(name, StringComparer.OrdinalIgnoreCase))
                    CustomFieldsHost.Children.Add(CreateCustomFieldUi(name, value));
            }
        } finally {
            _isUpdatingFields = false;
        }

        foreach (var f in _fields)
            ApplyValidation(f);

        UpdateIgnoreUi();
        UpdateProgress(animated: false);
        _baseline = Snapshot();

        // Не показываем пустую форму молча: иначе «Сохранить» тихо затрёт старые данные
        if (status == ProfileLoadStatus.Failed)
            await Dialogs.AlertAsync("Профиль не прочитан",
                "Не удалось прочитать сохранённый профиль: возможно, данные повреждены или перенесены с другого устройства. " +
                "Если сохранить новые данные, старые будут заменены.",
                DialogKind.Warning);
    }

    private void RefreshProfileChips()
    {
        var titles = _profiles.Select(p => p.Name).Append("+ Новый").ToArray();
        int activeIndex = _profiles.FindIndex(p => p.Id == _activeProfileId);
        if (activeIndex < 0)
            activeIndex = 0;

        ProfileChips.SetItems(titles, activeIndex);
        DeleteProfileButton.IsVisible = _profiles.Count > 1;
    }

    private async void OnProfileChipSelected(object? sender, int index)
    {
        if (_switchingProfile)
            return;

        _switchingProfile = true;
        try
        {
            if (index == _profiles.Count)
            {
                RefreshProfileChips();
                if (HasUnsaved && !await AskLeaveAsync())
                    return;

                var name = await Dialogs.PromptAsync(
                    "Новый профиль",
                    "Укажите название профиля, например «Личный», «ИП» или «Работа».",
                    "Создать",
                    "Отмена",
                    placeholder: "Название профиля",
                    maxLength: 40);

                if (string.IsNullOrWhiteSpace(name))
                    return;

                await ProfileStorage.CreateProfileAsync(name);
                await LoadAsync();
                Toast.Show($"Создан профиль «{name.Trim()}»", "user");
                return;
            }

            if (index < 0 || index >= _profiles.Count)
                return;

            var target = _profiles[index];
            if (target.Id == _activeProfileId)
                return;

            if (HasUnsaved && !await AskLeaveAsync())
            {
                RefreshProfileChips();
                return;
            }

            await ProfileStorage.SetActiveProfileAsync(target.Id);
            await LoadAsync();
        }
        finally
        {
            _switchingProfile = false;
        }
    }

    private async void OnRenameProfileClicked(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        var current = _profiles.FirstOrDefault(p => p.Id == _activeProfileId);
        if (current is null)
            return;

        var newName = await Dialogs.PromptAsync(
            "Переименовать профиль",
            "Введите новое название профиля.",
            "Сохранить",
            "Отмена",
            placeholder: "Название профиля",
            initialValue: current.Name,
            maxLength: 40);

        if (string.IsNullOrWhiteSpace(newName) || string.Equals(newName.Trim(), current.Name, StringComparison.Ordinal))
            return;

        if (await ProfileStorage.RenameProfileAsync(current.Id, newName))
        {
            await LoadAsync();
            Toast.Show("Профиль переименован", "user");
        }
    }

    private async void OnDeleteProfileClicked(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        if (_profiles.Count <= 1)
            return;

        var current = _profiles.FirstOrDefault(p => p.Id == _activeProfileId);
        if (current is null)
            return;

        if (!await Dialogs.ConfirmAsync(
                $"Удалить профиль «{current.Name}»?",
                "Реквизиты этого профиля будут стёрты с устройства.",
                "Удалить",
                DialogKind.Delete,
                danger: true))
            return;

        if (await ProfileStorage.DeleteProfileAsync(current.Id))
        {
            await LoadAsync();
            Toast.Show("Профиль удалён", "trash");
        }
    }

    // Значения из формы. normalize = true: в виде для сохранения (паспорт, счёт)
    private ProfileData ReadForm(bool normalize)
    {
        string Get(ProfileField field)
        {
            var text = _fields.First(f => f.Field == field).Entry.Text;
            return normalize ? ProfileRules.Normalize(field, text) : text ?? "";
        }

        var customDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in _customFields)
        {
            var val = c.Entry.Text?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(val))
                customDict[c.Name] = SmartInputHelper.IsDateField(c.Name)
                    ? SmartInputHelper.FormatDateForStorage(val)
                    : val;
        }

        return new ProfileData(
            FullName: Get(ProfileField.FullName),
            OrgName: Get(ProfileField.OrgName),
            Unp: Get(ProfileField.Unp),
            Address: Get(ProfileField.Address),
            Phone: Get(ProfileField.Phone),
            Passport: Get(ProfileField.Passport),
            Account: Get(ProfileField.Account),
            CustomFields: customDict);
    }

    // ===== Сохранение =====
    private async void OnSaveTapped(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        await TrySaveAsync(silent: false);
    }

    // true — профиль сохранён. silent: без сообщения «Готово» (при выходе со страницы)
    private async Task<bool> TrySaveAsync(bool silent)
    {
        foreach (var f in _fields)
            f.Entry.Unfocus();

        foreach (var c in _customFields)
            c.Entry.Unfocus();

        // Проверяем все поля; незаполненные пропускаем, неверные подсвечиваем
        var invalid = _fields.Where(f => !ApplyValidation(f)).ToList();
        UpdateIgnoreUi();

        if (invalid.Count > 0) {
            var names = string.Join(", ", invalid.Select(f => ProfileRules.DisplayName(f.Field)));

            if (!IgnoreCheck.IsChecked) {
                await Dialogs.AlertAsync("Проверьте данные",
                    "Исправьте поля, выделенные красным: " + names + ".\n" +
                    "Или отметьте «Игнорировать ошибки», чтобы сохранить как есть.",
                    DialogKind.Warning);

                var invalidEntry = invalid[0].Entry;
                await ProfileScroll.ScrollToAsync(invalidEntry, ScrollToPosition.Center, animated: false);
                invalidEntry.Focus();
                return false;
            }

            if (!await Dialogs.ConfirmAsync("Сохранить с ошибками?",
                    "Есть ошибки в полях: " + names + ". Документы могут заполниться неверно.",
                    "Сохранить"))
                return false;
        }

        try {
            var invalidFields = invalid.Select(f => f.Field).ToList();
            var profile = ReadForm(normalize: true) with {
                AcceptedFields = invalidFields.Select(f => f.ToString()).ToList()
            };
            await ProfileStorage.SaveAsync(profile);
            ProfileRules.SetAccepted(profile, invalidFields);

            _isUpdatingFields = true;
            try {
                // Показываем значения в том виде, в котором они сохранились
                foreach (var f in _fields)
                    f.Entry.Text = ProfileRules.Get(profile, f.Field);
            } finally {
                _isUpdatingFields = false;
            }

            // Принятые с ошибкой поля больше не красные, галочка прячется, процент пересчитан
            foreach (var f in _fields)
                ApplyValidation(f);

            IgnoreCheck.IsChecked = false;
            UpdateIgnoreUi();
            UpdateProgress(animated: false);
            _baseline = Snapshot();

            if (!silent)
            {
                HapticHelper.Success();
                Toast.Show("Профиль сохранён", "user");
            }

            return true;
        } catch (Exception ex) {
            await Dialogs.AlertAsync("Не удалось сохранить", ex.Message, DialogKind.Danger);
            return false;
        }
    }

    // ===== Проверка поля: красная рамка + подпись =====
    // Возвращает true, если ошибки нет (поле пустое или заполнено верно). Сама подсветка — в FieldValidationHelper
    private static bool ApplyValidation(FieldUi f)
        => FieldValidationHelper.Apply(f.Box, f.Error, ProfileRules.Validate(f.Field, f.Entry.Text));

    // ===== Прогресс заполнения =====
    private void UpdateProgress(bool animated)
    {
        var summary = ProfileRules.Summarize(ReadForm(normalize: false));
        ProgressValue.Text = $"{summary.Percent}%";
        ProgressHint.Text = summary.Hint;

        if (animated)
            _ = FillProgress.ProgressTo(summary.Progress, 180, Easing.CubicOut);
        else
            FillProgress.Progress = summary.Progress;
    }
}
