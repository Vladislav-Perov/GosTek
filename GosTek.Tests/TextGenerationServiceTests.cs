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
        Assert.Contains("Поле можно заполнить вручную.", error.Message);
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
    public async Task GenerateAsync_RejectsAmbiguousServerResponses(string response)
    {
        using var handler = new CaptureHandler(response);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Опоздал", TextGenerationKind.Explanation, null));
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
            service.GenerateAsync("Опоздал", TextGenerationKind.Explanation, null));
        Assert.Null(handler.Body);
    }

    [Fact]
    public async Task GenerateAsync_ReportsHttpStatusAndRayWithoutUsingServerErrorBody()
    {
        using var handler = new CaptureHandler("Untrusted response", HttpStatusCode.Forbidden);
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, new Uri("https://example.com/generate"));

        var error = await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("Опоздал", TextGenerationKind.Explanation, null));

        Assert.Contains("HTTP 403", error.Message);
        Assert.Contains("abcdef0123456789-FRA", error.Message);
        Assert.DoesNotContain("Untrusted response", error.Message);
        Assert.True(handler.ContentLength > 0);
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
            return result;
        }
    }
}
