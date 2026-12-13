namespace GosTek.Models;

public sealed record ChatRequest(string Message, string? PreviousText)
{
    public WritingOptions Options { get; init; } = new();
    public int Index { get; init; }
}
public sealed record ChatVariant(ChatRequest Request, string Text, string? CompareWith);

// Живёт только в пределах одного поля открытой формы. В облако уходит лишь ChatRequest.
public sealed class GenerationChat
{
    private readonly List<ChatVariant> _variants = [];
    public IReadOnlyList<ChatVariant> Variants => _variants;
    internal ChatRequest? Failed { get; private set; }
    public string Draft
    {
        get;
        set
        {
            if (field != value) Failed = null;
            field = value;
        }
    } = "";
    public string? Pending { get; private set; }
    public string? Selected { get; private set; }
    private string Prefix => Pending is null ? "" : $"{Pending}\nУточнение: ";
    public WritingOptions Options
    {
        get;
        set
        {
            if (field != value) Failed = null;
            field = value;
        }
    } = new();
    internal void RememberFailure(ChatRequest request, int offset) =>
        Failed = request with { Index = request.Index + offset };
    public int Remaining => Services.TextGenerationService.MaxMessageLength - Prefix.Length - Draft.Length - Options.Reserved;

    public ChatRequest Compose(bool revision) =>
        new(Prefix + Draft.Trim(), Selected ?? (revision && Options.Mode == WritingMode.Compose
            ? _variants.LastOrDefault(v => !v.Request.Options.IsComment)?.Text : null)) { Options = Options };

    public void Ask(ChatRequest request)
    {
        Pending = request.Message;
        Options = request.Options;
        Selected = request.PreviousText;
        Draft = "";
    }

    public void Select(string? text)
    {
        Failed = null;
        Pending = null;
        Selected = text;
    }

    public ChatVariant Add(ChatRequest request, string text, ChatVariant? regenerated = null)
    {
        var variant = new ChatVariant(request, text, regenerated?.Text ?? request.PreviousText);
        _variants.Add(variant);
        Select(null);
        Draft = "";
        return variant;
    }

    public static string[] Examples(TextGenerationKind kind) => kind == TextGenerationKind.Explanation
        ? ["Опоздал на занятие на 15 минут из-за задержки автобуса.",
           "Пропустил занятие из-за болезни. Составь объяснение одним предложением."]
        : ["Попроси перенести встречу с 10:00 на 12:00 одним предложением без обращения.",
           "Подготовь уведомление о переносе собрания на пятницу."];

    public static (string Start, string Change, string End) Difference(string source, string other)
    {
        if (source == other) return (source, "", "");
        int start = 0, end = 0;
        int limit = Math.Min(source.Length, other.Length);
        while (start < limit && source[start] == other[start])
            start++;
        while (start > 0 && start < source.Length && !char.IsWhiteSpace(source[start - 1]))
            start--;
        while (end < limit - start && source[^(end + 1)] == other[^(end + 1)])
            end++;
        while (end > 0 && !char.IsWhiteSpace(source[^end]))
            end--;
        return (source[..start], source[start..^end], source[^end..]);
    }
}
