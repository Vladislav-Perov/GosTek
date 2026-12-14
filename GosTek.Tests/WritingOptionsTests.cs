using System.Text.Json;
using GosTek.Models;
using GosTek.Services;

namespace GosTek.Tests;

public class WritingOptionsTests
{
    [Theory]
    [InlineData(WritingMode.Proofread, "орфографию", false)]
    [InlineData(WritingMode.Formalize, "деловой", false)]
    [InlineData(WritingMode.Check, "противоречия", true)]
    [InlineData(WritingMode.Explain, "простыми словами", true)]
    public void TransformationUsesSourceWithoutAskingForCause(WritingMode mode, string instruction, bool comment)
    {
        using var client = new HttpClient();
        var service = new TextGenerationService(client, new Uri("https://example.com"));
        var options = new WritingOptions(mode);
        var request = service.PrepareRequest("Опоздал", TextGenerationKind.Explanation, null, options);
        Assert.Null(GenerationQuality.Clarify(request.Payload));
        Assert.Contains(instruction, request.Payload.Message);
        Assert.Equal(comment, options.IsComment);
    }

    [Fact]
    public void BatchUsesDistinctMaskedInstructionsAndExistingWireContract()
    {
        using var client = new HttpClient();
        var service = new TextGenerationService(client, new Uri("https://example.com"));
        var options = new WritingOptions(Style: WritingStyle.Polite, Length: WritingLength.Short,
            Language: WritingLanguage.Belarusian, Count: 3);
        var messages = new HashSet<string>();
        for (int i = 0; i < 3; i++)
        {
            var payload = service.PrepareRequest("Контакт test@example.com", TextGenerationKind.DocumentText,
                null, options, i).Payload;
            var wire = JsonSerializer.Serialize(payload, TextGenerationJsonContext.Default.GenerationRequest);
            Assert.DoesNotContain("example.com", wire);
            Assert.Equal(2, JsonDocument.Parse(wire).RootElement.EnumerateObject().Count());
            Assert.Contains("белорусском", payload.Message);
            Assert.Contains("вежливый", payload.Message);
            Assert.True(messages.Add(payload.Message));
            Assert.Throws<AiAssistantException>(() => GenerationQuality.Validate(payload, "Першае. Другое."));
            GenerationQuality.Validate(payload, "Прашу перанесці сустрэчу.");
        }
    }

    [Fact]
    public void OptionsPreserveClarificationAndDoNotDuplicateInstructions()
    {
        using var client = new HttpClient();
        var service = new TextGenerationService(client, new Uri("https://example.com"));
        var chat = new GenerationChat { Options = new(Count: 2), Draft = "Опоздал" };
        var request = chat.Compose(false);
        var payload = service.PrepareRequest(request.Message, TextGenerationKind.Explanation, null, request.Options).Payload;
        Assert.NotNull(GenerationQuality.Clarify(payload));
        chat.Ask(request);
        chat.Draft = "Из-за автобуса";
        Assert.DoesNotContain("Задача Гостіка", chat.Compose(false).Message);
        Assert.Equal(4000 - chat.Compose(false).Message.Length - chat.Options.Reserved, chat.Remaining);
    }

    [Fact]
    public void CommentIsNeverImplicitRevisionSource()
    {
        var chat = new GenerationChat();
        chat.Add(new("Напиши", null), "Документ");
        chat.Add(new("Проверь", null) { Options = new(WritingMode.Check) }, "Комментарий");
        Assert.Equal("Документ", chat.Compose(true).PreviousText);
        Assert.Empty(new WritingOptions().Instructions(0));
    }

    [Theory]
    [InlineData("Причина", "причину")]
    [InlineData("Просьба", "действие")]
    [InlineData("Уведомление", "изменилось")]
    public void HintMatchesField(string label, string expected) =>
        Assert.Contains(expected, WritingOptions.Hint(label, TextGenerationKind.DocumentText));
}
