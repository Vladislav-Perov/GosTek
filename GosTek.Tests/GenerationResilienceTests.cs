using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GosTek.Models;
using GosTek.Services;

namespace GosTek.Tests;

public class GenerationResilienceTests
{
    private static readonly Uri Endpoint = new("https://example.com/generate");

    [Theory]
    [InlineData("Кавалёвай Ірыне Іванаўне", "[ФИО_1]")]
    [InlineData("Петровой Анне Сергеевне", "[ФИО_1]")]
    [InlineData("Иванову И. И.", "[ФИО_1]")]
    [InlineData("А.Б. Сидоровой", "[ФИО_1]")]
    [InlineData("вул. Якуба Коласа, 12А/2, кв. 8", "[АДРЕС_1]")]
    [InlineData("пр-т Независимости 45-17", "[АДРЕС_1]")]
    [InlineData("ул. 50 лет Победы, д. 4, корп. 2", "[АДРЕС_1]")]
    [InlineData("мкр. Восток, 12", "[АДРЕС_1]")]
    public async Task SensitiveTextIsMaskedOnWireAndRestoredExactly(string original, string marker)
    {
        using var handler = new Stub(_ => new HttpResponseMessage
        {
            Content = new StringContent(JsonSerializer.Serialize(new { text = marker }))
        });
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, Endpoint);
        var response = await service.GenerateAsync(original, TextGenerationKind.DocumentText, null);
        Assert.Equal(marker, handler.Messages.Single());
        Assert.Equal(original, response.Text);
    }

    [Fact]
    public async Task UnnumberedAliasCannotRestoreRealEmail()
    {
        using var handler = new Stub(_ => new HttpResponseMessage
        {
            Content = new StringContent("""{"text":"[EMAIL]"}""")
        });
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, Endpoint);
        await Assert.ThrowsAsync<AiAssistantException>(() =>
            service.GenerateAsync("test@example.com", TextGenerationKind.DocumentText, null));
        Assert.Throws<AiAssistantException>(() =>
            service.PrepareRequest("test@example.com", TextGenerationKind.DocumentText, "[EMAIL_1]"));
    }

    [Fact]
    public async Task LostConnectionDoesNotReplayUntilExplicitRetry()
    {
        using var handler = new Stub(n => n == 1 ? throw new IOException("lost") :
            new HttpResponseMessage { Content = new StringContent("""{"text":"Готово."}""") });
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, Endpoint);
        var chat = new GenerationChat { Options = new(Count: 3), Draft = "Перенос встречи" };
        var prompt = chat.Compose(false);
        var first = service.PrepareRequest(prompt.Message, TextGenerationKind.DocumentText, null, prompt.Options, 1);
        await Assert.ThrowsAsync<GenerationUnavailableException>(() => service.SendPreparedAsync(first, default));
        Assert.Single(handler.Messages);
        chat.RememberFailure(prompt, 1);
        var retry = chat.Failed!;
        var prepared = service.PrepareRequest(retry.Message, TextGenerationKind.DocumentText, null, retry.Options, retry.Index);
        Assert.Equal("Готово.", (await service.SendPreparedAsync(prepared, default)).Text);
        Assert.Equal(handler.Messages[0], handler.Messages[1]);
        chat.Draft = "Новый текст";
        Assert.Null(chat.Failed);
    }

    [Fact]
    public async Task TimeoutDoesNotAutoRetryAndCancellationDoesNotSpendAnotherAttempt()
    {
        using var handler = new SlowHandler();
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(150) };
        var service = new TextGenerationService(client, Endpoint);
        await Assert.ThrowsAsync<GenerationUnavailableException>(() =>
            service.GenerateAsync("Отложить встречу", TextGenerationKind.DocumentText, null));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GenerateAsync("Отложить встречу", TextGenerationKind.DocumentText, null, stop.Token));
        Assert.Equal(1, handler.Attempts);
        Assert.Equal(9, service.AvailableFor(1));
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        public int Attempts { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Attempts++;
            await Task.Delay(TimeSpan.FromSeconds(3), token);
            return new HttpResponseMessage();
        }
    }

    [Fact]
    public async Task RetryAfterBlocksRepeatedPost()
    {
        using var handler = new Stub(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(42)) }
        });
        using var client = new HttpClient(handler);
        var service = new TextGenerationService(client, Endpoint);
        for (int i = 0; i < 2; i++)
        {
            var failure = await Assert.ThrowsAsync<GenerationUnavailableException>(() =>
                service.GenerateAsync("Отложить встречу", TextGenerationKind.DocumentText, null));
            Assert.Contains("через", failure.Message);
            if (i == 0) Assert.Contains("42 с", failure.Message);
        }
        Assert.Single(handler.Messages);
    }

    [Fact]
    public void BatchCannotExceedMinuteQuotaAndRecoversAfterWindow()
    {
        var clock = new Clock();
        var quota = new GenerationQuota(clock);
        for (int i = 0; i < 8; i++) quota.Check(1, true);
        Assert.Throws<GenerationUnavailableException>(() => quota.Check(3));
        Assert.Equal(2, quota.Check(2));
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(10, quota.Check(3));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Stub(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Messages { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Messages.Add(json.RootElement.GetProperty("message").GetString()!);
            return respond(Messages.Count);
        }
    }
}
