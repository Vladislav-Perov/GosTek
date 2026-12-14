using System.Collections;

namespace GosTek.Views.Controls;

public sealed class ChoiceField : Button
{
    private IList? _itemsSource;
    private int _selectedIndex = -1;
    private string? _title;
    private bool _opening;

    public event EventHandler? SelectedIndexChanged;

    public ChoiceField()
    {
        FontFamily = "InterUi";
        FontSize = 14;
        SetDynamicResource(CornerRadiusProperty, "ButtonCornerRadius");
        MinimumHeightRequest = DeviceInfo.Platform == DevicePlatform.Android ? 48 : 40;
        LineBreakMode = LineBreakMode.WordWrap;
        Padding = new Thickness(12, 6);
        SetDynamicResource(TextColorProperty, "TextPrimary");
        SetDynamicResource(BackgroundColorProperty, "SecondaryAction");
        Clicked += OnClicked;
    }

    public string? Title
    {
        get => _title;
        set
        {
            _title = value;
            UpdateCaption();
        }
    }

    public IList? ItemsSource
    {
        get => _itemsSource;
        set
        {
            if (ReferenceEquals(_itemsSource, value))
                return;

            _itemsSource = value;
            if (_selectedIndex >= (_itemsSource?.Count ?? 0))
                SelectedIndex = -1;
            else
                UpdateCaption();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = value >= 0 && value < (_itemsSource?.Count ?? 0) ? value : -1;
            if (index == _selectedIndex)
                return;

            _selectedIndex = index;
            UpdateCaption();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem => _itemsSource is { } source && _selectedIndex >= 0 && _selectedIndex < source.Count
        ? source[_selectedIndex] : null;

    private string DialogTitle => string.IsNullOrWhiteSpace(_title) ? "Выберите значение" : _title;

    private void UpdateCaption()
    {
        Text = SelectedItem?.ToString() ?? DialogTitle;
        if (!string.IsNullOrWhiteSpace(_title))
            SemanticProperties.SetDescription(this, SelectedIndex < 0 ? DialogTitle : $"{DialogTitle}. {Text}");
    }

    private async void OnClicked(object? sender, EventArgs e)
    {
        if (_opening || _itemsSource is not { Count: > 0 } source)
            return;

        _opening = true;
        try
        {
            string[] options = source.Cast<object?>().Select(item => item?.ToString() ?? string.Empty).ToArray();
            int choice = await Dialogs.OptionsAsync(DialogTitle, options, SelectedIndex);
            if (choice >= 0 && ReferenceEquals(source, _itemsSource))
                SelectedIndex = choice;
        }
        finally
        {
            _opening = false;
        }
    }
}
