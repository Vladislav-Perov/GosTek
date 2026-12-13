using System.Globalization;
using GosTek.Services;

namespace GosTek.Views.Controls;

internal static class DateInputField
{
    internal static async Task<string?> PickDateAsync(string? currentText)
    {
        var calendar = new Calendar(SmartInputHelper.TryParseDate(currentText, out var date)
            ? date.Date
            : DateTime.Today);
        var body = new ScrollView { Content = calendar };
        Page? page = null;
        body.Loaded += (_, _) =>
        {
            page = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page is null)
                return;

            page.SizeChanged += ResizeCalendar;
            ResizeCalendar(null, EventArgs.Empty);
        };
        body.Unloaded += (_, _) =>
        {
            if (page is not null)
                page.SizeChanged -= ResizeCalendar;
            page = null;
        };

        var result = await Dialogs.PanelAsync(
            "Выбор даты",
            body,
            new DialogButton("Выбрать", DialogButtonStyle.Primary),
            new DialogButton("Отмена"));

        return result == 0 ? Format(calendar.SelectedDate) : null;

        void ResizeCalendar(object? sender, EventArgs e)
        {
            if (page is { Height: > 0 })
            {
                // Keep the dialog heading and its action buttons visible as the window shrinks.
                const double dialogChromeHeight = 250;
                body.MaximumHeightRequest = Math.Max(64, page.Height - dialogChromeHeight);
            }
        }
    }

    private static string Format(DateTime date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private sealed class Calendar : VerticalStackLayout
    {
        private const int DaysPerWeek = 7;
        private const int MaxWeeks = 6;
        private const double DayHeight = 44;
        private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
        private static readonly string[] Weekdays = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"];

        private readonly DateTime _today = DateTime.Today;
        private readonly Label _monthLabel = new()
        {
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };
        private readonly Label _selectionLabel = new() { FontSize = 14, VerticalTextAlignment = TextAlignment.Center };
        private readonly Button _previousYear;
        private readonly Button _previousMonth;
        private readonly Button _nextMonth;
        private readonly Button _nextYear;
        private readonly Button[] _days = new Button[DaysPerWeek * MaxWeeks];

        private DateTime _month;
        public DateTime SelectedDate { get; private set; }

        public Calendar(DateTime selectedDate)
        {
            SelectedDate = selectedDate;
            _month = FirstOfMonth(selectedDate);
            Spacing = 8;

            _previousYear = NavigationButton("«", "Предыдущий год", -12);
            _previousMonth = NavigationButton("‹", "Предыдущий месяц", -1);
            _nextMonth = NavigationButton("›", "Следующий месяц", 1);
            _nextYear = NavigationButton("»", "Следующий год", 12);

            var header = new Grid { ColumnSpacing = 4 };
            header.ColumnDefinitions.Add(new ColumnDefinition(36));
            header.ColumnDefinitions.Add(new ColumnDefinition(36));
            header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            header.ColumnDefinitions.Add(new ColumnDefinition(36));
            header.ColumnDefinitions.Add(new ColumnDefinition(36));
            SemanticProperties.SetHeadingLevel(_monthLabel, SemanticHeadingLevel.Level2);
            header.Add(_previousYear, 0, 0);
            header.Add(_previousMonth, 1, 0);
            header.Add(_monthLabel, 2, 0);
            header.Add(_nextMonth, 3, 0);
            header.Add(_nextYear, 4, 0);
            Children.Add(header);

            var selection = new Grid { ColumnSpacing = 8 };
            selection.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            selection.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var todayButton = MakeButton("Сегодня");
            todayButton.Padding = new Thickness(10, 0);
            todayButton.Clicked += (_, _) => SelectDate(_today);
            _selectionLabel.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            selection.Add(_selectionLabel, 0, 0);
            selection.Add(todayButton, 1, 0);
            Children.Add(selection);

            var monthGrid = new Grid { ColumnSpacing = 2, RowSpacing = 2 };
            monthGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int row = 0; row < MaxWeeks; row++)
                monthGrid.RowDefinitions.Add(new RowDefinition(DayHeight));

            for (int column = 0; column < DaysPerWeek; column++)
            {
                monthGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var weekday = new Label
                {
                    Text = Weekdays[column],
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                };
                weekday.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
                monthGrid.Add(weekday, column, 0);
            }

            for (int index = 0; index < _days.Length; index++)
            {
                var cellIndex = index;
                var day = MakeButton(string.Empty);
                day.MinimumHeightRequest = DayHeight;
                day.Clicked += (_, _) => SelectDate(_month.AddDays(cellIndex - MonthOffset));
                _days[index] = day;
                monthGrid.Add(day, index % DaysPerWeek, 1 + index / DaysPerWeek);
            }

            Children.Add(monthGrid);
            UpdateMonth();
        }

        private int MonthOffset => ((int)_month.DayOfWeek + DaysPerWeek - (int)DayOfWeek.Monday) % DaysPerWeek;
        private int MonthIndex => (_month.Year - 1) * 12 + _month.Month - 1;

        private static DateTime FirstOfMonth(DateTime date) => new(date.Year, date.Month, 1);

        private Button NavigationButton(string glyph, string description, int step)
        {
            var button = MakeButton(glyph);
            button.FontSize = 22;
            SemanticProperties.SetDescription(button, description);
            button.Clicked += (_, _) =>
            {
                if (CanMove(step))
                {
                    _month = _month.AddMonths(step);
                    UpdateMonth();
                }
            };
            return button;
        }

        private bool CanMove(int step) => MonthIndex + step is >= 0 and < 9999 * 12;

        private void SelectDate(DateTime date)
        {
            SelectedDate = date;
            _month = FirstOfMonth(date);
            UpdateMonth();
        }

        private void UpdateMonth()
        {
            var monthName = Russian.DateTimeFormat.GetMonthName(_month.Month);
            var year = _month.Year.ToString("D4", CultureInfo.InvariantCulture);
            _monthLabel.Text = $"{Russian.TextInfo.ToTitleCase(monthName)} {year}";
            _selectionLabel.Text = $"Выбрано {Format(SelectedDate)}";
            _previousYear.IsEnabled = CanMove(-12);
            _previousMonth.IsEnabled = CanMove(-1);
            _nextMonth.IsEnabled = CanMove(1);
            _nextYear.IsEnabled = CanMove(12);

            var offset = MonthOffset;
            var dayCount = DateTime.DaysInMonth(_month.Year, _month.Month);
            for (int index = 0; index < _days.Length; index++)
            {
                var day = _days[index];
                var dayNumber = index - offset + 1;
                day.IsVisible = dayNumber >= 1 && dayNumber <= dayCount;
                if (!day.IsVisible)
                    continue;

                var date = _month.AddDays(dayNumber - 1);
                var isSelected = date == SelectedDate;
                var isToday = date == _today;
                day.Text = dayNumber.ToString(CultureInfo.InvariantCulture);
                day.FontAttributes = isSelected || isToday ? FontAttributes.Bold : FontAttributes.None;
                day.BorderWidth = isToday && !isSelected ? 1 : 0;
                day.SetDynamicResource(Button.BorderColorProperty, "AccentGreen");
                day.SetDynamicResource(Button.BackgroundColorProperty, isSelected ? "ActionBg" : "SecondaryAction");
                day.SetDynamicResource(Button.TextColorProperty, isSelected ? "ActionText" : "TextPrimary");

                var description = date.ToString("d MMMM yyyy, dddd", Russian);
                if (isToday)
                    description += ", сегодня";
                if (isSelected)
                    description += ", выбрано";
                SemanticProperties.SetDescription(day, description);
            }
        }

        private static Button MakeButton(string text) => new()
        {
            Text = text,
            FontSize = 14,
            Padding = new Thickness(0),
            MinimumWidthRequest = 0,
            CornerRadius = 6,
        };
    }
}
