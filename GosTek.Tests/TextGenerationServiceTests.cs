using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using GosTek.Models;
using GosTek.Services;

namespace GosTek.Tests;

public class TextGenerationServiceTests
{
    [Theory]
    [InlineData(false, "Проверьте подключение")]
    [InlineData(true, "не ответил вовремя")]
    public async Task GenerateAsync_WhenNetworkFails_OffersManualCompletion(bool timedOut, string reason)
    {
        using var handler = new NetworkFailureHandler(timedOut);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Тестовая формулировка", TextGenerationKind.Explanation, null));

        Assert.Contains(reason, error.Message);
        Assert.True(error.CanRetry);
        Assert.Contains("Поле можно заполнить вручную.", error.Message);
    }

    [Theory]
    [InlineData("ул. Якуба Коласа, 12А/2, кв. 7", "АДРЕС")]
    [InlineData("вул. Янкі Купалы, 3", "АДРЕС")]
    [InlineData("г. Минск, ул. Якуба Коласа, 12А/2, кв. 7", "АДРЕС")]
    [InlineData("г. Минск, вул. Янкі Купалы, 3", "АДРЕС")]
    [InlineData("Иванову Ивану Ивановичу", "ФИО")]
    [InlineData("Петровой Анне Сергеевне", "ФИО")]
    public async Task MasksAndRestoresSensitiveValues(string value, string kind)
    {
        var token = $"[{kind}_1]";
        using var handler = new CaptureHandler(JsonSerializer.Serialize(new { text = $"Получатель: {token}." }));
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var answer = await service.GenerateAsync($"Получатель: {value}", TextGenerationKind.DocumentText, null);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal($"Получатель: {token}", body.RootElement.GetProperty("message").GetString());
        Assert.Equal($"Получатель: {value}.", answer.Text);
    }

    [Fact]
    public async Task InterruptedRequestCanBeResentWithoutAutomaticDuplicate()
    {
        using var handler = new IntermittentHandler();
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        Task<TextGenerationResult> Send() => service.GenerateAsync("Задержка 5 мин", TextGenerationKind.DocumentText, null);
        Assert.True((await Assert.ThrowsAsync<AiAssistantException>(Send)).CanRetry);
        Assert.Single(handler.Bodies);
        Assert.Equal("Задержка составила 5 минут.", (await Send()).Text);
        Assert.Equal(2, handler.Bodies.Count);
        Assert.Equal(handler.Bodies[0], handler.Bodies[1]);
    }

    private sealed class IntermittentHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(token));
            if (Bodies.Count == 1) throw new IOException("Disconnected");
            return new HttpResponseMessage { Content = new StringContent(
                JsonSerializer.Serialize(new { text = "Задержка составила 5 минут." }), Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task RateLimitShowsServerDelay()
    {
        using var handler = new CaptureHandler("{}", HttpStatusCode.TooManyRequests);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Задержка 5 мин", TextGenerationKind.DocumentText, null));
        Assert.Contains("через 60 с", error.Message);
        Assert.False(error.CanRetry);
    }

    [Theory]
    [InlineData(408, true)]
    [InlineData(502, true)]
    [InlineData(504, true)]
    [InlineData(403, false)]
    [InlineData(429, false)]
    public async Task RetryOnlyForTransientHttpErrors(int status, bool retry)
    {
        using var client = new HttpClient(new CaptureHandler("{}", (HttpStatusCode)status));
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Задержка 5 мин", TextGenerationKind.DocumentText, null));
        Assert.Equal(retry, error.CanRetry);
        Assert.Contains($"HTTP {status}", error.Message);
    }

    [Fact]
    public void AbsoluteRetryTimeUsesServerClock()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.Date = DateTimeOffset.UnixEpoch;
        response.Headers.RetryAfter = new(DateTimeOffset.UnixEpoch.AddSeconds(42));
        Assert.Contains("через 42 с", TextGenerationService.RateLimitMessage(response));
        response.Headers.RetryAfter = new(DateTimeOffset.UnixEpoch);
        Assert.Contains("позже", TextGenerationService.RateLimitMessage(response));
    }

    private sealed class NetworkFailureHandler(bool timedOut) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(timedOut
                ? new TaskCanceledException()
                : new HttpRequestException("Test connection failure", new SocketException((int)SocketError.NetworkDown)));
    }

    [Fact]
    public async Task GenerateAsync_SendsOnlyChatTextAndKind()
    {
        using var handler = new CaptureHandler("""{"text":"Готовый текст.","question":null}""");
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        var result = await service.GenerateAsync("Опоздал из-за транспорта", TextGenerationKind.Explanation, null);

        Assert.Equal("Готовый текст.", result.Text);
        using var request = JsonDocument.Parse(handler.Body!);
        Assert.Equal(["message", "kind"], request.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("explanation", request.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task GenerateAsync_RevisionMasksBothPartsAndRestoresDistinctValues()
    {
        using var handler = new CaptureHandler("""{"text":"[ПАСПОРТ_1], [ПАСПОРТ_3]","question":null}""");
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        var result = await service.GenerateAsync("Добавь MP1234567", TextGenerationKind.DocumentText,
            "Первый документ: AB7654321");

        Assert.DoesNotContain("MP1234567", handler.Body);
        Assert.DoesNotContain("AB7654321", handler.Body);
        using var request = JsonDocument.Parse(handler.Body!);
        Assert.Contains("[ПАСПОРТ_3]", request.RootElement.GetProperty("previousText").GetString());
        Assert.Equal("MP1234567, AB7654321", result.Text);
    }

    [Theory]
    [InlineData("""{"text":"Текст","question":"Вопрос?"}""")]
    [InlineData("""{"text":null,"question":null}""")]
    [InlineData("""{"text":"Я, [ФИО_1], работаю в компании","question":null}""")]
    [InlineData("""{"text":"Должность [Название_компании]","question":null}""")]
    [InlineData("""{"text":null,"question":"Уточните [дату]"}""")]
    [InlineData("""{"text":null,"question":"Какие у вас ФИО?"}""")]
    [InlineData("""{"text":null,"question":"Что произошло? Где это было?"}""")]
    [InlineData("""{"text":null,"question":"Вы опоздали на 35 минут?"}""")]
    public async Task GenerateAsync_RejectsAmbiguousServerResponses(string response)
    {
        using var handler = new CaptureHandler(response);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Опоздал из-за автобуса", TextGenerationKind.Explanation, null));
    }

    [Fact]
    public async Task GenerateAsync_PreservesExistingReference()
    {
        using var handler = new CaptureHandler("""{"text":"Источник [1]","question":null}""");
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var result = await service.GenerateAsync("Оставь ссылку [1]", TextGenerationKind.DocumentText, null);
        Assert.Equal("Источник [1]", result.Text);
    }

    [Fact]
    public async Task GenerateAsync_MissingEndpointDoesNotSendRequest()
    {
        using var handler = new CaptureHandler("{}");
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, null);

        await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Опоздал из-за автобуса", TextGenerationKind.Explanation, null));
        Assert.Null(handler.Body);
    }

    [Fact]
    public async Task GenerateAsync_ReportsHttpStatusAndRayWithoutUsingServerErrorBody()
    {
        using var handler = new CaptureHandler("Untrusted response", HttpStatusCode.Forbidden);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Опоздал из-за автобуса", TextGenerationKind.Explanation, null));

        Assert.Contains("HTTP 403", error.Message);
        Assert.Contains("abcdef0123456789-FRA", error.Message);
        Assert.DoesNotContain("Untrusted response", error.Message);
        Assert.True(handler.ContentLength > 0);
    }

    [Theory]
    [InlineData("Помоги составить объяснительную.", TextGenerationKind.Explanation, "Что произошло?")]
    [InlineData("Помогите мне написать объяснительную записку", TextGenerationKind.Explanation, "Что произошло?")]
    [InlineData("Опоздал на занятие на 15 минут", TextGenerationKind.Explanation, "По какой причине это произошло?")]
    [InlineData("Напиши заявление", TextGenerationKind.DocumentText, "О чём должен быть текст документа?")]
    public async Task MissingDetailsAskOneQuestionLocally(string message, TextGenerationKind kind, string question)
    {
        using var handler = new CaptureHandler("{}");
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var answer = await service.GenerateAsync(message, kind, null);
        Assert.Equal(question, answer.Question);
        Assert.Null(answer.Text);
        Assert.Null(handler.Body);
    }

    [Theory]
    [InlineData("Опоздал из-за автобуса", "Я опоздал сегодня из-за автобуса.", "даты")]
    [InlineData("Встреча в 10:00", "Встреча в 10:30.", "числа")]
    [InlineData("Задержка 5 минут", "Задержка составила 5 часов.", "единицы")]
    [InlineData("Встреча 12 мая", "Встреча 12 июня.", "даты")]
    [InlineData("Прошу выдать справку", "Прошу выдать справку Ивану.", "имя")]
    [InlineData("Задержался в пути", "Я задержался из-за ремонта дороги.", "обстоятельства")]
    [InlineData("Опоздал из-за автобуса", "Опоздал из-за семейных обстоятельств.", "обстоятельства")]
    [InlineData("Опоздал из-за автобуса", "Обязуюсь впредь не опаздывать.", "обязательства")]
    [InlineData("Опоздал из-за автобуса", "Приношу извинения за опоздание.", "извинения")]
    [InlineData("Контакт test@example.com", "Уважаемый [EMAIL_1], перенесите встречу.", "обращение")]
    [InlineData("Просьба до 2 слов", "Прошу перенести встречу.", "объёму")]
    [InlineData("Опиши одним предложением", "Я опоздал. Автобус задержался.", "объёму")]
    [InlineData("Ответ ровно 3 слова", "Прошу перенести.", "объёму")]
    [InlineData("Объясни опоздание", "Я опоздал. Я опоздал.", "повторяется")]
    [InlineData("Объясни опоздание", "Я задержался, что привело к опозданию.", "повторяется")]
    [InlineData("Уведомление о встрече", "Привет, встреча отменена.", "стилю")]
    [InlineData("Сократи", "Я опоздал.", "сокращении", "Я опоздал на занятие из-за автобуса.")]
    [InlineData("Сократи", "Я согласен.", "сокращении", "Я не согласен на перенос встречи.")]
    [InlineData("Сократи", "Я опоздал.", "сокращении", "Я опоздал на 15 минут.")]
    [InlineData("Сократи", "Я опоздал на занятие.", "короче", "Я опоздал.")]
    public async Task UnsafeVariantIsNotOffered(string message, string text, string reason, string? previous = null)
    {
        using var handler = new CaptureHandler(JsonSerializer.Serialize(new { text }));
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync(message, TextGenerationKind.DocumentText, previous));
        Assert.Contains(reason, error.Message);
    }

    [Theory]
    [InlineData("Сократи до десяти слов", "Опоздал на 15 минут из‑за задержки автобуса.", "Я опоздал на занятие на 15 минут из-за задержки автобуса.")]
    [InlineData("Сегодня встреча в 10:00. Перенести на 12:00", "Прошу перенести встречу с 10:00 на 12:00.", null)]
    [InlineData("Добавь извинения за задержку", "Приношу извинения за задержку.", null)]
    [InlineData("Контакт test@example.com", "Контакт для связи: [EMAIL_1].", null)]
    [InlineData("Задержка 5 мин", "Задержка составила 5 минут.", null)]
    public async Task GroundedVariantIsAccepted(string message, string text, string? previous)
    {
        using var handler = new CaptureHandler(JsonSerializer.Serialize(new { text }));
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));
        var answer = await service.GenerateAsync(message, TextGenerationKind.DocumentText, previous);
        Assert.Equal(text.Replace("[EMAIL_1]", "test@example.com"), answer.Text);
    }

    private sealed class CaptureHandler(string response, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? Body { get; private set; }
        public long? ContentLength { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ContentLength = request.Content!.Headers.ContentLength;
            Body = await request.Content.ReadAsStringAsync(cancellationToken);
            var result = new HttpResponseMessage(status)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            };
            result.Headers.Add("CF-Ray", "abcdef0123456789-FRA");
            result.Headers.Add("Retry-After", "60");
            return result;
        }
    }
}
