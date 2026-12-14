using GosTek.Models;
using GosTek.Services;

namespace GosTek.Tests;

public class GenerationChatTests
{
    [Fact]
    public void PartialReplyRetryExpiresWhenSelectionOrOptionsChange()
    {
        var chat = new GenerationChat { Draft = "Задержка 5 мин", Options = new(Count: 3) };
        var request = chat.Compose(false);
        chat.Add(request, "Задержка составила 5 минут.");
        var snapshot = chat.RetryState;
        chat.Select(chat.Variants[0].Text);
        Assert.NotEqual(snapshot, chat.RetryState);
        chat.Select(null);
        Assert.Equal(snapshot, chat.RetryState);
        chat.Options = new(Count: 2);
        Assert.NotEqual(snapshot, chat.RetryState);
    }

    [Fact]
    public void DraftIsLocalToFieldAndCounterIncludesClarification()
    {
        var chat = new GenerationChat { Draft = "Помоги составить объяснительную" };
        chat.Ask(chat.Compose(false));
        Assert.Empty(chat.Draft);
        chat.Draft = "Опоздал из-за автобуса";
        var message = chat.Compose(false).Message;
        Assert.Equal("Помоги составить объяснительную\nУточнение: Опоздал из-за автобуса", message);
        Assert.Equal(TextGenerationService.MaxMessageLength - message.Length, chat.Remaining);
        Assert.Empty(new GenerationChat().Draft);
        chat.Select(null);
        Assert.Null(chat.Pending);
        Assert.Equal("Опоздал из-за автобуса", chat.Draft);
    }

    [Fact]
    public void RegenerationReusesRequestAndComparesWithItsOwnVariant()
    {
        var chat = new GenerationChat { Draft = "Перенеси встречу" };
        var first = chat.Add(chat.Compose(false), "Первый ответ");
        Assert.Empty(chat.Draft);
        chat.Draft = "Сократи";
        var second = chat.Add(chat.Compose(true), "Второй");
        Assert.Equal(first.Text, second.CompareWith);
        var again = chat.Add(second.Request, "Третий", second);
        Assert.Equal("Сократи", again.Request.Message);
        Assert.Equal(first.Text, again.Request.PreviousText);
        Assert.Equal(second.Text, again.CompareWith);
        Assert.Equal(3, chat.Variants.Count);
        Assert.Null(chat.Compose(false).PreviousText);
        chat.Select(first.Text);
        Assert.Equal(first.Text, chat.Compose(false).PreviousText);
    }

    [Fact]
    public void ClarificationDoesNotDiscardSelectedVariant()
    {
        var chat = new GenerationChat { Draft = "Исправь" };
        chat.Select("Вариант для правки");
        chat.Ask(chat.Compose(false));
        chat.Draft = "Убери подпись";
        Assert.Equal("Вариант для правки", chat.Compose(false).PreviousText);
        Assert.EndsWith("Убери подпись", chat.Compose(false).Message);
    }

    [Theory]
    [InlineData("Встреча в среду утром", "Встреча в пятницу утром", "среду")]
    [InlineData("Без изменений", "Без изменений", "")]
    [InlineData("Прошу перенести", "Перенести", "Прошу перенести")]
    [InlineData("Новый вариант", "", "Новый вариант")]
    public void ComparisonKeepsWholeText(string a, string b, string expected)
    {
        var (start, change, end) = GenerationChat.Difference(a, b);
        Assert.Equal(expected, change);
        Assert.Equal(a, start + change + end);
    }

    [Fact]
    public async Task CancellationKeepsDraftAndDoesNotAddAnswer()
    {
        var chat = new GenerationChat { Draft = "Перенеси встречу" };
        using var cts = new CancellationTokenSource();
        using var client = new HttpClient(new PendingHandler(cts));
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GenerateAsync(chat.Draft, TextGenerationKind.DocumentText, null, cts.Token));
        Assert.Equal("Перенеси встречу", chat.Draft);
        Assert.Empty(chat.Variants);
    }

    private sealed class PendingHandler(CancellationTokenSource cts) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            cts.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        }
    }
}
