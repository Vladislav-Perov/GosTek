/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Страница аудита оформления документов Word по стандартам ГОСТ с пакетным и точечным исправлением
 * СОДЕРЖИМОЕ: CheckPage
 * ЗАВИСИМОСТИ: GosTek.Services.DocumentChecker, GosTek.Models.CheckModels, GosTek.Views.CheckGroupVm, GosTek.Services.ExportService, GosTek.Services.CustomRulesService, GosTek.Helpers
 * ==============================================================================
 */
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using GosTek.Helpers;
using GosTek.Models;
using GosTek.Resources.Styles;
using GosTek.Services;
using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

// В Shapes есть одноимённый Path
using Path = System.IO.Path;
using MauiPath = Microsoft.Maui.Controls.Shapes.Path;

namespace GosTek.Views;

/// <summary>
/// Экран «Проверка»: выбрать .docx, проверить оформление по набору правил,
/// исправить замечания (целиком или точечно) и сохранить исправленную копию.
///
/// Исходный файл никогда не меняется: проверка и исправления идут по рабочей копии в кэше приложения.
/// </summary>
public partial class CheckPage : ContentPage
{

    private string? _workPath;                 // рабочая копия; null, пока файл не выбран
    private string _sourceName = "";           // имя исходного файла (для имени копии)
    private DocumentInfo _info = new(null, 0);
    private long _sourceSize;

    private List<RuleSet> _allRules = new();
    private List<CheckIssue> _rawIssues = new(); // полный результат последней проверки
    private readonly HashSet<(IssueKind Kind, int Index, string Text)> _rejectedIssues = new(); // отклонённые элементы и карточки
    private readonly List<string> _appliedFixes = new();
    private int _initialScore = 100;
    private string? _status;

    private bool _busy;

    public ObservableCollection<CheckGroupVm> IssueGroups { get; } = new();
    public ObservableCollection<CheckGroupVm> Issues => IssueGroups;
    public bool HasIssues => IssueGroups.Count > 0;
    public bool NoIssues => _workPath != null && _rawIssues.Count == 0;
    public bool HasHiddenIssues => _rejectedIssues.Count > 0;
    public string HiddenIssuesText => $"Скрыто замечаний: {_rejectedIssues.Count}";
    public bool HasFixableIssues => IssueGroups.Any(i => i.CanFix);

    public ICommand ToggleExpandCommand { get; }
    public ICommand LoadMoreCommand { get; }
    public ICommand AcceptItemCommand { get; }
    public ICommand RejectItemCommand { get; }
    public ICommand AcceptGroupCommand { get; }
    public ICommand RejectGroupCommand { get; }
    public ICommand AcceptAllCommand { get; }

    // Для обратной совместимости
    public ICommand AcceptFixCommand => AcceptGroupCommand;
    public ICommand RejectFixCommand => RejectGroupCommand;

    public CheckPage()
    {
        InitializeComponent();

        ToggleExpandCommand = new Command<CheckGroupVm>(group =>
        {
            try { ToggleExpand(group); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[ToggleExpandCommand] Error: {ex.Message}"); }
        });
        LoadMoreCommand = new Command<CheckGroupVm>(group =>
        {
            try
            {
                if (_busy || group == null) return;
                HapticHelper.Click();
                group.LoadMore(CheckGroupVm.PageSize);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LoadMoreCommand] Error: {ex.Message}");
            }
        });
        AcceptItemCommand = new Command<CheckItemVm>(async item =>
        {
            try { await AcceptItemAsync(item); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[AcceptItemCommand] Error: {ex.Message}"); }
        });
        RejectItemCommand = new Command<CheckItemVm>(item =>
        {
            try { RejectItem(item); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[RejectItemCommand] Error: {ex.Message}"); }
        });
        AcceptGroupCommand = new Command<CheckGroupVm>(async group =>
        {
            try { await AcceptGroupAsync(group); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[AcceptGroupCommand] Error: {ex.Message}"); }
        });
        RejectGroupCommand = new Command<CheckGroupVm>(group =>
        {
            try { RejectGroup(group); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[RejectGroupCommand] Error: {ex.Message}"); }
        });
        AcceptAllCommand = new Command(async () =>
        {
            try { await AcceptAllAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[AcceptAllCommand] Error: {ex.Message}"); }
        });
        BindingContext = this;

        RuleChips.ShowArrows = true;
        _allRules = CustomRulesService.Instance.GetAllRules().ToList();
        var chipTitles = _allRules.Select(p => p.Title).ToList();
        chipTitles.Add("+");
        RuleChips.SetItems(chipTitles);
        RuleChips.SelectionChanged += OnRuleChanged;

#if WINDOWS
        var drop = new DropGestureRecognizer();
        drop.Drop += OnDropFile;
        DropzoneBorder.GestureRecognizers.Add(drop);
#endif

        UpdateUi();
    }

    private RuleSet CurrentRules
    {
        get {
            int i = RuleChips.SelectedIndex;
            return (i >= 0 && i < _allRules.Count) ? _allRules[i] : (_allRules.Count > 0 ? _allRules[0] : RuleSets.MasterRule);
        }
    }

    private CancellationTokenSource? _pulseCts;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        WireCardsContainer();
        await RefreshRulesAsync();
        if (_workPath is null)
            StartChoosePulse();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SettingsOverlay.Dismiss();
        StopChoosePulse();
    }

    private void StartChoosePulse()
    {
        if (_workPath is not null)
            return;

        StopChoosePulse();
        _pulseCts = new CancellationTokenSource();
        _ = AnimationHelper.AnimatePulseAsync(PrimaryButton, _pulseCts.Token);
    }

    private void StopChoosePulse()
    {
        _pulseCts?.Cancel();
        _pulseCts?.Dispose();
        _pulseCts = null;
        AnimationHelper.StopPulse(PrimaryButton);
    }

    private async Task RefreshRulesAsync()
    {
        await CustomRulesService.Instance.LoadRulesAsync();
        _allRules = CustomRulesService.Instance.GetAllRules().ToList();

        Dispatcher.Dispatch(() =>
        {
            string targetId = RuleEditorPage.LastSavedRuleId ?? Preferences.Get("active_rule_id", RuleSets.MasterRuleId);
            RuleEditorPage.LastSavedRuleId = null;

            // Миграция старых Id в MasterRuleId
            targetId = CustomRulesService.NormalizeRuleId(targetId);

            int targetIndex = _allRules.FindIndex(r => r.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase));
            if (targetIndex < 0)
                targetIndex = 0; // Если правило было удалено, переключаем на «Основной ГОСТ»

            var chipTitles = _allRules.Select(r => r.Title).ToList();
            chipTitles.Add("+");

            RuleChips.SetItems(chipTitles, targetIndex);
            Preferences.Set("active_rule_id", CurrentRules.Id);

            UpdateUi();
        });
    }

    // =====================================================================
    //  ВЫБОР ФАЙЛА
    // =====================================================================

    private async void OnPickTapped(object? sender, TappedEventArgs e) => await PickAsync();

    private async Task PickAsync()
    {
        HapticHelper.Click();
        if (_busy)
            return;

        FileResult? picked;
        try {
            picked = await DocumentPicker.PickFileAsync("Выберите документ Word", DocumentPicker.WordFiles);
        } catch (Exception ex) {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось выбрать файл", ex.Message, DialogKind.Danger);
            return;
        }

        if (picked is null)
            return;

        if (!picked.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) {
            await Dialogs.AlertAsync("Нужен файл Word",
                "Проверяются только документы в формате .docx. Старые .doc сохраните в Word как .docx.");
            return;
        }

        await LoadDocumentAsync(picked.FileName, picked.OpenReadAsync);
    }

    // Выбран другой набор правил: перепроверяем текущую рабочую копию
    private async void OnRuleChanged(object? sender, int index)
    {
        if (index == _allRules.Count)
        {
            // Нажат чип «+» — восстанавливаем выбор и открываем редактор с новым правилом
            string activeId = Preferences.Get("active_rule_id", RuleSets.MasterRuleId);
            int restoreIndex = _allRules.FindIndex(r => r.Id.Equals(activeId, StringComparison.OrdinalIgnoreCase));
            if (restoreIndex < 0) restoreIndex = 0;
            RuleChips.SelectedIndex = restoreIndex;

            await CreateNewRuleAndOpenEditorAsync();
            return;
        }

        Preferences.Set("active_rule_id", CurrentRules.Id);
        UpdateUi();

        if (_workPath is null || _busy)
            return;

        SetBusy(true);
        try {
            var path = _workPath;
            var rules = CurrentRules;
            var swCheck = Stopwatch.StartNew();
            var raw = await Task.Run(() => DocumentChecker.Check(path, rules));
            swCheck.Stop();
            System.Diagnostics.Debug.WriteLine($"[PERF] Check (OnRuleChanged): {swCheck.ElapsedMilliseconds} ms, found {raw.Count} issues");

            _rejectedIssues.Clear();
            _appliedFixes.Clear();
            _rawIssues = raw;
            _initialScore = CheckReportService.CalculateComplianceScore(raw);
            _status = null;

            UpdateIssueGroupsInPlace(raw);
        } catch (Exception ex) {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось проверить файл", ex.Message, DialogKind.Danger);
        } finally {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task CreateNewRuleAndOpenEditorAsync()
    {
        if (_busy)
            return;

        HapticHelper.Click();
        var newRule = CustomRulesService.Instance.CreateNewRule();
        if (!await CustomRulesService.Instance.SaveRuleAsync(newRule))
        {
            await Dialogs.AlertAsync("Не удалось создать правило", "Повторите попытку.", DialogKind.Danger);
            return;
        }
        RuleEditorPage.TargetRule = newRule;
        RuleEditorPage.LastSavedRuleId = newRule.Id;
        await Shell.Current.GoToAsync("RuleEditorPage");
    }

    private async void OnEditCurrentRuleTapped(object? sender, EventArgs e)
    {
        if (_busy) return;
        var curr = CurrentRules;
        RuleEditorPage.TargetRule = curr;
        RuleEditorPage.BaselineRule = RuleSets.MasterRule;
        await Shell.Current.GoToAsync("RuleEditorPage");
    }

    // =====================================================================
    //  ИСПРАВЛЕНИЯ И КОМАНДЫ КАРТОЧЕК
    // =====================================================================

    private CheckGroupVm CreateGroupVm(CheckIssue issue)
    {
        return new CheckGroupVm(
            issue,
            onRejectGroup: g => RejectGroup(g),
            onAcceptGroup: g => AcceptGroupAsync(g),
            onRejectItem: item => RejectItem(item),
            onAcceptItem: item => AcceptItemAsync(item));
    }

    private void AttachGroupCommands(CheckGroupVm group)
    {
        group.OnRejectGroup = g => RejectGroup(g);
        group.OnAcceptGroup = g => AcceptGroupAsync(g);
        group.OnRejectItem = item => RejectItem(item);
        group.OnAcceptItem = item => AcceptItemAsync(item);
    }

    private void ToggleExpand(CheckGroupVm? group)
    {
        if (_busy || group == null)
            return;

        HapticHelper.Click();
        group.IsExpanded = !group.IsExpanded;
    }

    private void RejectItem(CheckItemVm? item)
    {
        if (_busy || item == null)
            return;

        HapticHelper.Click();
        _rejectedIssues.Add((item.Parent.Issue.Kind, item.Index, item.Text));
        Toast.Show("Замечание скрыто", "info");
        ApplyRejectionFilter();
        UpdateUi();
    }

    private void RejectGroup(CheckGroupVm? group)
    {
        if (_busy || group == null)
            return;

        HapticHelper.Click();
        if (group.Issue.Items != null && group.Issue.Items.Count > 0)
        {
            foreach (var it in group.Issue.Items)
            {
                _rejectedIssues.Add((group.Issue.Kind, it.Index, it.Text));
            }
        }
        else
        {
            _rejectedIssues.Add((group.Issue.Kind, -1, group.Issue.Title));
        }

        Toast.Show("Замечание скрыто", "info");
        ApplyRejectionFilter();
        UpdateUi();
    }

    private async Task AcceptItemAsync(CheckItemVm? item)
    {
        if (item == null || _busy || _workPath == null)
            return;

        if (!item.CanFix)
        {
            Toast.Show("Это замечание необходимо поправить вручную в Word", "info");
            return;
        }

        SetBusy(true);
        try
        {
            var path = _workPath;
            var rules = CurrentRules;
            var kind = item.Parent.Issue.Kind;
            var indices = new HashSet<int> { item.Index };
            var samples = new Dictionary<int, string> { [item.Index] = item.Text };

            var swFix = Stopwatch.StartNew();
            int changed = await Task.Run(() => DocumentChecker.FixItems(path, rules, kind, indices, samples));
            swFix.Stop();
            System.Diagnostics.Debug.WriteLine($"[PERF] FixItems ({kind}, {indices.Count} items): {swFix.ElapsedMilliseconds} ms, changed: {changed}");

            if (changed > 0)
            {
                RecordAppliedFix(item.Parent.Issue, item.Text);
                HapticHelper.Success();
                Toast.Show("Исправление применено", "check");
            }
            await RecheckAsync();
        }
        catch (IOException ioEx)
        {
            System.Diagnostics.Debug.WriteLine("IOException: " + ioEx.Message);
            await Dialogs.AlertAsync("Файл заблокирован",
                "Не удалось сохранить изменения: файл открыт в другой программе (например, Microsoft Word). Закройте его и повторите попытку.", DialogKind.Danger);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось исправить", ex.Message, DialogKind.Danger);
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task AcceptGroupAsync(CheckGroupVm? group)
    {
        if (group == null || _busy || _workPath == null)
            return;

        if (!group.CanFix)
        {
            Toast.Show("Это замечание необходимо поправить вручную в Word", "info");
            return;
        }

        SetBusy(true);
        try
        {
            var path = _workPath;
            var rules = CurrentRules;
            var issue = group.Issue;
            int changed;
            var swFix = Stopwatch.StartNew();

            if (issue.Items != null && issue.Items.Count > 0)
            {
                changed = await Task.Run(() =>
                {
                    var indices = issue.Items.Select(it => it.Index).ToHashSet();
                    var samples = issue.Items.ToDictionary(it => it.Index, it => it.Text);
                    return DocumentChecker.FixItems(path, rules, issue.Kind, indices, samples);
                });
            }
            else
            {
                changed = await Task.Run(() => DocumentChecker.Fix(path, rules, new[] { issue.Kind }));
            }
            swFix.Stop();
            System.Diagnostics.Debug.WriteLine($"[PERF] Fix/FixItems ({issue.Kind}): {swFix.ElapsedMilliseconds} ms, changed: {changed}");

            if (changed > 0)
            {
                RecordAppliedFix(issue);
                HapticHelper.Success();
                Toast.Show("Исправление применено", "check");
            }
            await RecheckAsync();
        }
        catch (IOException ioEx)
        {
            System.Diagnostics.Debug.WriteLine("IOException: " + ioEx.Message);
            await Dialogs.AlertAsync("Файл заблокирован",
                "Не удалось сохранить изменения: файл открыт в другой программе (например, Microsoft Word). Закройте его и повторите попытку.", DialogKind.Danger);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось исправить", ex.Message, DialogKind.Danger);
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task AcceptAllAsync()
    {
        if (_busy || _workPath is null)
            return;

        var fixable = IssueGroups.Where(i => i.CanFix).ToList();
        if (fixable.Count == 0)
            return;

        SetBusy(true);
        try
        {
            var path = _workPath;
            var rules = CurrentRules;
            var kinds = fixable.Select(t => t.Issue.Kind).Distinct().ToList();

            var swFix = Stopwatch.StartNew();
            int changes = await Task.Run(() => DocumentChecker.Fix(path, rules, kinds));
            swFix.Stop();
            System.Diagnostics.Debug.WriteLine($"[PERF] Fix ({string.Join(", ", kinds)}): {swFix.ElapsedMilliseconds} ms, changed: {changes}");

            if (changes > 0)
            {
                foreach (var group in fixable)
                    RecordAppliedFix(group.Issue);
                HapticHelper.Success();
                Toast.Show($"Исправлено замечаний: {changes}", "check_ok");
            }
            _status = changes > 0
                ? $"Исправлено: {RuFormat.Count(changes, "изменение", "изменения", "изменений")}."
                : null;

            await RecheckAsync();
        }
        catch (IOException ioEx)
        {
            System.Diagnostics.Debug.WriteLine("IOException: " + ioEx.Message);
            await Dialogs.AlertAsync("Файл заблокирован",
                "Не удалось сохранить изменения: файл открыт в другой программе (например, Microsoft Word). Закройте его и повторите попытку.", DialogKind.Danger);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось исправить", ex.Message, DialogKind.Danger);
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private async Task RecheckAsync()
    {
        if (_workPath == null)
            return;

        var path = _workPath;
        var rules = CurrentRules;
        var swCheck = Stopwatch.StartNew();
        var raw = await Task.Run(() => DocumentChecker.Check(path, rules));
        swCheck.Stop();
        System.Diagnostics.Debug.WriteLine($"[PERF] Check (RecheckAsync): {swCheck.ElapsedMilliseconds} ms, found {raw.Count} issues");

        _rawIssues = raw;
        // В RecheckAsync не вызываем ReadInfo (сохраняем размер и число страниц прежними)
        System.Diagnostics.Debug.WriteLine("[PERF] ReadInfo skipped in RecheckAsync (preserved size & pages)");

        ApplyRejectionFilter();
    }

    private void OnShowHiddenClicked(object? sender, EventArgs e)
    {
        if (_busy)
            return;

        _rejectedIssues.Clear();
        ApplyRejectionFilter();
        UpdateUi();
    }

    private void ApplyRejectionFilter()
    {
        var filtered = CheckIssueFilter.FilterIssues(_rawIssues, _rejectedIssues);
        UpdateIssueGroupsInPlace(filtered);
    }

    private void UpdateIssueGroupsInPlace(IReadOnlyList<CheckIssue> newIssues)
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(() => UpdateIssueGroupsInPlace(newIssues));
            return;
        }

        var sw = Stopwatch.StartNew();

        // 1. Удаляем группы, которых больше нет в замечаниях
        var newKindSet = new HashSet<IssueKind>(newIssues.Select(i => i.Kind));
        for (int i = IssueGroups.Count - 1; i >= 0; i--)
        {
            if (!newKindSet.Contains(IssueGroups[i].Issue.Kind))
            {
                IssueGroups[i].Dispose();
                IssueGroups.RemoveAt(i);
            }
        }

        // 2. Обновляем оставшиеся и добавляем новые, соблюдая порядок
        var existingByKind = IssueGroups.ToDictionary(g => g.Issue.Kind);

        for (int i = 0; i < newIssues.Count; i++)
        {
            var issue = newIssues[i];
            if (existingByKind.TryGetValue(issue.Kind, out var existingGroup))
            {
                // Обновляем на месте — свойство IsExpanded сохраняется
                existingGroup.UpdateIssue(issue);

                int currentIndex = IssueGroups.IndexOf(existingGroup);
                if (currentIndex != i)
                {
                    IssueGroups.Move(currentIndex, i);
                }
            }
            else
            {
                // Новая группа замечаний
                var newGroup = CreateGroupVm(issue);
                IssueGroups.Insert(i, newGroup);
                existingByKind[issue.Kind] = newGroup;
            }
        }

        sw.Stop();
        System.Diagnostics.Debug.WriteLine($"[PERF] Update IssueGroups in-place: {sw.ElapsedMilliseconds} ms, count: {IssueGroups.Count}");

        WireCardsContainer();
    }

    private async void OnPrimaryTapped(object? sender, TappedEventArgs e)
    {
        StopChoosePulse();
        HapticHelper.Click();
        if (_busy)
            return;

        var fixable = IssueGroups.Where(i => i.CanFix).ToList();
        if (_workPath is not null && fixable.Count > 0)
            await AcceptAllAsync();
        else
            await PickAsync();
    }

    private async void OnCloseDocumentClicked(object? sender, EventArgs e)
    {
        if (_busy || _workPath is null)
            return;

        var path = _workPath;
        if (!await Dialogs.ConfirmAsync("Закрыть документ?",
            "Несохранённые исправления будут потеряны.", "Закрыть") || _busy || _workPath != path)
            return;

        _workPath = null;
        _rawIssues.Clear();
        _rejectedIssues.Clear();
        _appliedFixes.Clear();
        _initialScore = 100;
        _status = null;
        CheckDocumentImport.DeleteWorkingCopy(path);
        UpdateIssueGroupsInPlace(_rawIssues);
        UpdateUi();
    }

    private async void OnSaveCopyTapped(object? sender, TappedEventArgs e)
    {
        if (_busy || _workPath is null)
            return;

        SetBusy(true);
        try {
            var stem = Path.GetFileNameWithoutExtension(_sourceName);
            var name = ExportService.SafeFileName(stem + "_исправлено", "Документ_исправлено");

            var result = await ExportService.SaveCopyAsync(_workPath, name);
            if (result is null)
                return;

            SetBusy(false);
            HapticHelper.Success();
            Toast.Show("Копия сохранена", "save");
            await ExportService.AfterSaveAsync(result);
        } catch (Exception ex) {
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            await Dialogs.AlertAsync("Не удалось сохранить", ex.Message, DialogKind.Danger);
        } finally {
            SetBusy(false);
        }
    }

    // =====================================================================
    //  ВНЕШНИЙ ВИД
    // =====================================================================

    private void SetBusy(bool busy)
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(() => SetBusy(busy));
            return;
        }

        _busy = busy;
        Loader.IsVisible = busy;
        Loader.IsRunning = busy;

        ActionBar.IsEnabled = !busy;
        PrimaryButton.IsEnabled = !busy;
        PrimaryButton.Opacity = busy ? 0.6 : 1.0;
        SaveButton.IsEnabled = !busy;
        SaveButton.Opacity = busy ? 0.6 : 1.0;

        ResultPanel.IsEnabled = !busy;
        ResultPanel.Opacity = busy ? 0.65 : 1.0;

        DropzoneBorder.IsEnabled = !busy;
        FileSelectedCard.IsEnabled = !busy;
        RuleChips.IsEnabled = !busy;
        EditCurrentRuleLabel.IsEnabled = !busy;
    }

    private void UpdateUi()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(UpdateUi);
            return;
        }

        bool hasFile = _workPath is not null;

        DropzoneBorder.IsVisible = !hasFile;
        EmptyPanel.IsVisible = !hasFile;
        ResultPanel.IsVisible = hasFile;
        FileSelectedCard.IsVisible = hasFile;

        OnPropertyChanged(nameof(IssueGroups));
        OnPropertyChanged(nameof(Issues));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(NoIssues));
        OnPropertyChanged(nameof(HasHiddenIssues));
        OnPropertyChanged(nameof(HiddenIssuesText));
        OnPropertyChanged(nameof(HasFixableIssues));

        RuleNote.Text = CurrentRules.Description;
        RuleNote.IsVisible = !string.IsNullOrWhiteSpace(CurrentRules.Description);

        if (!hasFile) {
            FileNameLabel.Text = "Документ не выбран";
            FileInfoLabel.Text = "Подойдёт файл Word (.docx)";
            PickLabel.Text = "Выбрать";
            PrimaryLabel.Text = "Выбрать документ";
            SaveButton.IsVisible = false;
            Grid.SetColumnSpan(PrimaryButton, 2);
            StartChoosePulse();
            return;
        }

        StopChoosePulse();

        FileNameLabel.Text = _sourceName;
        FileInfoLabel.Text = BuildInfoText();
        PickLabel.Text = "Заменить";

        var fixable = IssueGroups.Where(i => i.CanFix).ToList();

        // Главная кнопка: исправить (если есть что), иначе снова выбрать
        if (fixable.Count > 0) {
            PrimaryLabel.Text = $"Исправить всё ({fixable.Count})";
            SaveButton.IsVisible = false;
            Grid.SetColumnSpan(PrimaryButton, 2);
        } else {
            PrimaryLabel.Text = "Выбрать другой";
            SaveButton.IsVisible = true;
            Grid.SetColumnSpan(PrimaryButton, 1);
        }

        // Сообщение о статусе после правки
        StatusLabel.Text = _status;
        StatusLabel.IsVisible = _status is not null;

        UpdateComplianceUi();
    }

    private void RecordAppliedFix(CheckIssue issue, string? itemText = null)
    {
        var diff = issue.HasDiff ? $" ({issue.Actual ?? "—"} → {issue.Expected ?? "—"})" : "";
        var entry = string.IsNullOrWhiteSpace(itemText)
            ? $"{issue.Title}{diff}"
            : $"{issue.Title}{diff}: «{itemText}»";

        if (!_appliedFixes.Contains(entry, StringComparer.Ordinal))
            _appliedFixes.Add(entry);
    }

    private void UpdateComplianceUi()
    {
        int current = CheckReportService.CalculateComplianceScore(_rawIssues);
        ComplianceScoreLabel.Text = $"{current}%";
        ComplianceProgress.Progress = current / 100.0;

        var (textKey, bgKey) = current >= 85
            ? ("SuccessText", "SuccessBg")
            : current >= 50
                ? ("WarnColor", "WarnSoftBg")
                : ("BadColor", "BadSoftBg");

        ComplianceScoreLabel.SetDynamicResource(Label.TextColorProperty, textKey);
        ComplianceBadge.SetDynamicResource(VisualElement.BackgroundColorProperty, bgKey);
        ComplianceProgress.SetDynamicResource(ProgressBar.ProgressColorProperty, textKey);

        if (_appliedFixes.Count > 0 || _initialScore != current)
            ComplianceHintLabel.Text = $"Было: {_initialScore}% → Стало: {current}%";
        else if (_rawIssues.Count == 0)
            ComplianceHintLabel.Text = "Документ полностью соответствует выбранным правилам";
        else
            ComplianceHintLabel.Text = $"Обнаружено групп замечаний: {_rawIssues.Count}";
    }

    private async void OnReportClicked(object? sender, EventArgs e)
    {
        if (_busy || _workPath is null)
            return;

        HapticHelper.Click();
        int current = CheckReportService.CalculateComplianceScore(_rawIssues);
        var report = CheckReportService.BuildReport(
            _sourceName,
            CurrentRules,
            _info,
            _sourceSize,
            _initialScore,
            current,
            _appliedFixes,
            _rawIssues,
            _rejectedIssues.Count);

        var preview = report.Length > 1100 ? report[..1100] + "\n…" : report;
        var choice = await Dialogs.ChoiceAsync(
            "Справка о проверке",
            preview,
            DialogKind.Info,
            new DialogButton("Скопировать", DialogButtonStyle.Primary),
            new DialogButton("Сохранить .txt"),
            new DialogButton("Закрыть"));

        if (choice == 0)
        {
            await Clipboard.Default.SetTextAsync(report);
            HapticHelper.Success();
            Toast.Show("Справка скопирована", "check_ok");
        }
        else if (choice == 1)
        {
            SetBusy(true);
            try
            {
                var stem = Path.GetFileNameWithoutExtension(_sourceName);
                var safeName = ExportService.SafeFileName(stem + "_справка", "Документ_справка");
                var tempTxt = Path.Combine(FileSaveService.CacheDirectory, $"report_{Guid.NewGuid():N}.txt");
                Directory.CreateDirectory(FileSaveService.CacheDirectory);
                await File.WriteAllTextAsync(tempTxt, report, System.Text.Encoding.UTF8);
                try
                {
                    var result = await ExportService.SaveCopyAsync(tempTxt, safeName, ".txt");
                    if (result is not null)
                    {
                        SetBusy(false);
                        HapticHelper.Success();
                        Toast.Show("Справка сохранена", "save");
                        await ExportService.AfterSaveAsync(result);
                    }
                }
                finally
                {
                    try { File.Delete(tempTxt); } catch { }
                }
            }
            catch (Exception ex)
            {
                await Dialogs.AlertAsync("Не удалось сохранить справку", ex.Message, DialogKind.Danger);
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    private async void OnDropFile(object? sender, DropEventArgs e)
    {
        if (_busy) return;
        try
        {
            var text = await e.Data.GetTextAsync();
            if (!string.IsNullOrWhiteSpace(text) && File.Exists(text) && text.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                await LoadDocumentAsync(Path.GetFileName(text), () => Task.FromResult<Stream>(
                    new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                        bufferSize: 4096, useAsync: true)));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DropFile] Ошибка: {ex.Message}");
        }
    }

    private async Task LoadDocumentAsync(string fileName, Func<Task<Stream>> openReadAsync)
    {
        if (_busy)
            return;

        SetBusy(true);
        try
        {
            var rulesService = CustomRulesService.Instance;
            var matchedRule = rulesService.MatchRuleSetForTemplate(fileName);
            int matchIndex = _allRules.FindIndex(rule => rule.Id.Equals(matchedRule.Id, StringComparison.OrdinalIgnoreCase));
            var rules = matchIndex >= 0 ? _allRules[matchIndex] : CurrentRules;
            var category = rulesService.ExtractCategoryFromFileName(fileName);

            var imported = await CheckDocumentImport.LoadAsync(FileSystem.CacheDirectory, openReadAsync, rules);
            var previousPath = _workPath;
            _workPath = imported.Path;
            _sourceName = fileName;
            _sourceSize = imported.Size;
            _info = imported.Info;
            _rawIssues = imported.Issues;
            _rejectedIssues.Clear();
            _appliedFixes.Clear();
            _initialScore = CheckReportService.CalculateComplianceScore(imported.Issues);
            CheckDocumentImport.DeleteWorkingCopy(previousPath);

            if (matchIndex >= 0)
            {
                RuleChips.SelectedIndex = matchIndex;
                Preferences.Set("active_rule_id", matchedRule.Id);
            }

            _status = !string.IsNullOrWhiteSpace(category) && matchedRule.Id != RuleSets.MasterRuleId
                ? $"Автоматически применено правило «{matchedRule.Title}» для категории «{category}»."
                : null;
            UpdateIssueGroupsInPlace(imported.Issues);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LoadDocument] {ex}");
            await Dialogs.AlertAsync("Не удалось проверить файл", ex.Message, DialogKind.Danger);
        }
        finally
        {
            SetBusy(false);
            UpdateUi();
        }
    }

    private string BuildInfoText()
    {
        var parts = new List<string> { RuFormat.FileSize(_sourceSize) };

        if (_info.Pages is { } pages)
            parts.Add(RuFormat.Count(pages, "страница", "страницы", "страниц"));
        if (_info.Paragraphs > 0)
            parts.Add(RuFormat.Count(_info.Paragraphs, "абзац", "абзаца", "абзацев"));

        return string.Join(" • ", parts);
    }

    private void WireCardsContainer()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(WireCardsContainer);
            return;
        }

        if (ResultPanel == null) return;

        foreach (var child in ResultPanel.Children)
        {
            if (child is VerticalStackLayout vsl && BindableLayout.GetItemsSource(vsl) == IssueGroups)
            {
                vsl.ChildAdded -= OnCardViewAdded;
                vsl.ChildAdded += OnCardViewAdded;

                foreach (var card in vsl.Children)
                {
                    if (card is Element elem)
                        WireCardView(elem);
                }
                break;
            }
        }
    }

    private void OnCardViewAdded(object? sender, ElementEventArgs e)
    {
        WireCardView(e.Element);
    }

    private void WireCardView(Element element)
    {
        FindAndWireMoreLabel(element);
    }

    private void FindAndWireMoreLabel(Element parent)
    {
        if (parent is Label lbl)
        {
            if (lbl.FontAttributes == FontAttributes.Italic &&
                (lbl.HorizontalOptions.Alignment == LayoutAlignment.Center || lbl.HorizontalOptions == LayoutOptions.Center))
            {
                if (lbl.GestureRecognizers.Count == 0)
                {
                    var tap = new TapGestureRecognizer();
                    tap.Tapped += (s, e) =>
                    {
                        if (_busy) return;
                        if (lbl.BindingContext is CheckGroupVm group)
                        {
                            HapticHelper.Click();
                            group.LoadMore(CheckGroupVm.PageSize);
                        }
                    };
                    lbl.GestureRecognizers.Add(tap);
                    lbl.TextDecorations = TextDecorations.Underline;
                    lbl.SetDynamicResource(Label.TextColorProperty, "BrandGreen");
                }
            }
        }

        if (parent is Border border && border.Content != null)
        {
            FindAndWireMoreLabel(border.Content);
        }
        else if (parent is Layout layout)
        {
            foreach (var child in layout.Children)
            {
                if (child is Element elemChild)
                    FindAndWireMoreLabel(elemChild);
            }
        }
        else if (parent is ContentView cv && cv.Content != null)
        {
            FindAndWireMoreLabel(cv.Content);
        }
    }
}
