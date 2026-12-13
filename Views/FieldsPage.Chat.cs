using GosTek.Models;
using GosTek.Views.Controls;

namespace GosTek.Views;

public partial class FieldsPage
{
    private sealed class ChatPanel
    {
        public GenerationChat Chat { get; } = new();
        public VerticalStackLayout Messages { get; } = new() { Spacing = 10 };
        public List<View> Anchors { get; } = [];
    }

    private readonly Dictionary<FieldUi, ChatPanel> _chats = [];
    private ChatPanel _panel = new();
    private VerticalStackLayout ChatMessagesStack => _panel.Messages;

    // После изменения высоты редактора и добавления кнопок старый ScrollView
    // ещё не знает итоговой высоты ответа. Ждём компоновки последнего элемента.
    private void RevealReply(ChatPanel panel, View? anchor = null)
    {
        if (panel.Messages.Children.LastOrDefault() is not View last) return;
        void Reveal()
        {
            if (!ReferenceEquals(panel, _panel) || !ChatOverlay.IsVisible ||
                panel.Messages.Children.LastOrDefault() != last) return;
            _ = ChatScrollView.ScrollToAsync(anchor ?? last,
                anchor is null ? ScrollToPosition.End : ScrollToPosition.Start, false);
        }
        void OnMeasured(object? sender, EventArgs args)
        {
            if (last.Height <= 0) return;
            last.SizeChanged -= OnMeasured;
            Dispatcher.Dispatch(Reveal);
        }
        if (last.Height > 0) Dispatcher.Dispatch(Reveal);
        else last.SizeChanged += OnMeasured;
    }

    private void SelectChat(FieldUi field)
    {
        if (!_chats.TryGetValue(field, out var panel))
            _chats[field] = panel = new();
        _panel = panel;
        ChatHost.Content = panel.Messages;
        ChatInput.Text = panel.Chat.Draft;
        if (panel.Messages.Count == 0)
        {
            var explanation = field.Field.TextGeneration == TextGenerationKind.Explanation;
            AddBotMessageBubble(explanation
                ? "Я Ліст. Помогу составить объяснительную. Расскажите, что произошло и почему."
                : "Я Ліст. Помогу подготовить текст для этого поля. Укажите вид документа и опишите ситуацию.");
            panel.Messages.Add(ChatCaption(WritingOptions.Hint(GetDisplayLabel(field.Field.Label),
                field.Field.TextGeneration!.Value)));
            panel.Messages.Add(ChatCaption("Примеры запросов"));
            foreach (var example in GenerationChat.Examples(field.Field.TextGeneration!.Value))
            {
                var button = new Button
                {
                    Text = example, LineBreakMode = LineBreakMode.WordWrap, FontSize = 14,
                    Padding = new Thickness(12, 9), HorizontalOptions = LayoutOptions.Fill
                };
                button.Clicked += async (_, _) =>
                {
                    if (_chatRequestCts is not null || !ReferenceEquals(panel, _panel)) return;
                    if (!string.IsNullOrWhiteSpace(ChatInput.Text) &&
                        !await Dialogs.ConfirmAsync("Вставить пример?", "Текущий запрос будет заменён.", "Вставить"))
                        return;
                    panel.Chat.Select(null);
                    panel.Chat.Options = new();
                    ChatInput.Text = example;
                    ChatInput.Focus();
                };
                panel.Messages.Add(button);
            }
        }
        RefreshChatControls();
    }

    private static Label ChatCaption(string text)
    {
        var label = new Label { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }

    private static readonly string[] Tasks = ["Составить текст", "Исправить ошибки", "Деловой текст",
        "Проверить логику", "Объяснить смысл"];

    private async void OnChatOptionsClicked(object? sender, EventArgs e)
    {
        var panel = _panel;
        if (_chatRequestCts is not null || _consentDialogOpen) return;
        var options = panel.Chat.Options;
        var layout = new VerticalStackLayout { Spacing = 6 };
        Picker Choice(string title, string[] items, int index)
        {
            layout.Add(ChatCaption(title));
            var picker = new Picker { Title = title, ItemsSource = items, SelectedIndex = index };
            picker.SetDynamicResource(Picker.TextColorProperty, "TextPrimary");
            SemanticProperties.SetDescription(picker, title);
            layout.Add(picker);
            return picker;
        }
        var mode = Choice("Задача", Tasks, (int)options.Mode);
        var style = Choice("Стиль", ["По задаче", "Официальный", "Нейтральный", "Вежливый"], (int)options.Style);
        var length = Choice("Объём", ["По задаче", "До 1 предложения", "До 3 предложений", "До 5 предложений"], (int)options.Length);
        var language = Choice("Язык", ["Как в запросе", "Русский", "Беларуская"], (int)options.Language);
        var count = Choice("Количество запросов", ["Один", "Два", "Три"], options.Count - 1);
        void Update()
        {
            var proofread = mode.SelectedIndex == (int)WritingMode.Proofread;
            style.IsEnabled = length.IsEnabled = language.IsEnabled = count.IsEnabled = !proofread;
        }
        mode.SelectedIndexChanged += (_, _) => Update();
        Update();
        var result = await Dialogs.PanelAsync("Параметры поля",
            new ScrollView { Content = layout, HeightRequest = Math.Clamp(Height * .48, 150, 410) },
            new DialogButton("Применить", DialogButtonStyle.Primary), new DialogButton("Отмена"));
        if (result != 0 || !ReferenceEquals(panel, _panel) || _chatRequestCts is not null ||
            new[] { mode, style, length, language, count }.Any(p => p.SelectedIndex < 0)) return;
        panel.Chat.Options = mode.SelectedIndex == (int)WritingMode.Proofread
            ? new(WritingMode.Proofread)
            : new((WritingMode)mode.SelectedIndex, (WritingStyle)style.SelectedIndex,
                (WritingLength)length.SelectedIndex, (WritingLanguage)language.SelectedIndex, count.SelectedIndex + 1);
        RefreshChatControls();
    }

    private void RefreshChatControls()
    {
        var chat = _panel.Chat;
        ChatOptionsButton.Text = chat.Options == new WritingOptions() ? "Параметры"
            : $"{Tasks[(int)chat.Options.Mode]} · ×{chat.Options.Count}";
        ChatInput.Placeholder = chat.Pending is not null ? "Ответьте на вопрос Ліста"
            : chat.Options.Mode != WritingMode.Compose && chat.Selected is null ? "Введите исходный текст"
            : chat.Selected is not null ? "Что изменить в этом варианте?" : "Опишите ситуацию";
        ChatCounter.Text = chat.Remaining >= 0 ? $"Осталось {chat.Remaining}" : $"Сократите на {-chat.Remaining}";
        ChatCounter.SetDynamicResource(Label.TextColorProperty, chat.Remaining < 0 ? "BadColor" : "TextSecondary");
        ChatHistoryButton.IsVisible = chat.Variants.Count > 0;
        ChatHistoryButton.Text = $"Варианты ({chat.Variants.Count})";
        ChatResetButton.IsVisible = chat.Pending is not null || chat.Selected is not null || chat.Failed is not null;
        SendButton.Text = chat.Failed is null ? "Отправить" : "Повторить";
        SendButton.IsEnabled = _chatRequestCts is null && (chat.Failed is not null ||
            (chat.Remaining >= 0 && !string.IsNullOrWhiteSpace(chat.Draft)));
    }

    private void OnChatInputChanged(object? sender, TextChangedEventArgs e)
    {
        if (_generationField is null) return;
        _panel.Chat.Draft = e.NewTextValue ?? "";
        RefreshChatControls();
    }

    private void OnChatResetClicked(object? sender, EventArgs e)
    {
        if (_chatRequestCts is not null) return;
        _panel.Chat.Select(null);
        RefreshChatControls();
        ChatInput.Focus();
    }

    private async void OnChatHistoryClicked(object? sender, EventArgs e)
    {
        var panel = _panel;
        var options = panel.Chat.Variants.Select((v, i) =>
        {
            var line = v.Text.ReplaceLineEndings(" ");
            return $"{i + 1}. " + (line.Length <= 36 ? line : line[..35] + "…");
        }).ToArray();
        int index = await Dialogs.OptionsAsync("Варианты Ліста", options);
        if (index >= 0 && ReferenceEquals(panel, _panel) && index < panel.Anchors.Count)
            await ChatScrollView.ScrollToAsync(panel.Anchors[index], ScrollToPosition.Start, true);
    }

    private void AddVariantTools(ChatVariant variant)
    {
        var panel = _panel;
        var tools = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        void Add(string title, Func<Task> run)
        {
            var button = new Button { Text = title, FontSize = 13, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(9, 5) };
            button.Clicked += async (_, _) =>
            {
                if (ReferenceEquals(_panel, panel) && _chatRequestCts is null)
                    await run();
            };
            tools.Children.Add(button);
        }

        Add("Копировать", async () =>
        {
            try
            {
                await Clipboard.Default.SetTextAsync(variant.Text);
                Toast.Show("Ответ скопирован");
            }
            catch (Exception)
            {
                Toast.Show("Не удалось скопировать ответ", "alert");
            }
        });
        if (variant.CompareWith is { } before)
            Add("Сравнить", () => CompareAsync(before, variant.Text));
        Add("Сгенерировать заново", () => SendChatMessageAsync(variant));
        panel.Messages.Add(tools);
    }

    private static async Task CompareAsync(string original, string revised)
    {
        var content = new VerticalStackLayout { Spacing = 10 };
        void Add(string title, string text, string baseline)
        {
            content.Add(ChatCaption(title));
            var parts = GenerationChat.Difference(text, baseline);
            var label = new Label { FontSize = 15, FormattedText = new FormattedString() };
            label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
            label.FormattedText.Spans.Add(new Span { Text = parts.Start });
            label.FormattedText.Spans.Add(new Span { Text = parts.Change, FontAttributes = FontAttributes.Bold });
            label.FormattedText.Spans.Add(new Span { Text = parts.End });
            content.Add(label);
        }
        Add("Исходный вариант", original, revised);
        Add("Новый вариант", revised, original);
        await Dialogs.PanelAsync(original == revised ? "Варианты совпадают" : "Сравнение вариантов",
            new ScrollView { Content = content, MaximumHeightRequest = 300 }, new DialogButton("Закрыть"));
    }

    private void OnChatInputHandlerChanged(object? sender, EventArgs e)
    {
#if WINDOWS
        if (sender is Editor { Handler.PlatformView: Microsoft.UI.Xaml.Controls.TextBox box })
            box.PreviewKeyDown += OnChatKey;
#endif
    }

    private void OnChatInputHandlerChanging(object? sender, HandlerChangingEventArgs e)
    {
#if WINDOWS
        if (e.OldHandler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox box)
            box.PreviewKeyDown -= OnChatKey;
#endif
    }

#if WINDOWS
    private async void OnChatKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != global::Windows.System.VirtualKey.Enter) return;
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(global::Windows.System.VirtualKey.Shift);
        if (shift.HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down)) return;
        e.Handled = true;
        if (SendButton.IsEnabled && !e.KeyStatus.WasKeyDown)
            await SendChatMessageAsync();
    }
#endif
}
