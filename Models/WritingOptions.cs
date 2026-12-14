namespace GosTek.Models;

public enum WritingMode { Compose, Proofread, Formalize, Check, Explain }
public enum WritingStyle { Default, Official, Neutral, Polite }
public enum WritingLength { Default, Short, Medium, Detailed }
public enum WritingLanguage { Default, Russian, Belarusian }

public sealed record WritingOptions(
    WritingMode Mode = WritingMode.Compose,
    WritingStyle Style = WritingStyle.Default,
    WritingLength Length = WritingLength.Default,
    WritingLanguage Language = WritingLanguage.Default,
    int Count = 1)
{
    public bool IsComment => Mode is WritingMode.Check or WritingMode.Explain;
    public int Reserved => Enumerable.Range(0, Count).Max(i => Instructions(i).Length);

    public string Instructions(int index)
    {
        if (Count is < 1 or > 3 || index < 0 || index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var steps = new List<string>();
        switch (Mode)
        {
            case WritingMode.Proofread: steps.Add("Исправь только орфографию и пунктуацию, сохрани смысл и лексику."); break;
            case WritingMode.Formalize: steps.Add("Преобразуй разговорный текст в деловой, сохрани факты."); break;
            case WritingMode.Check: steps.Add("Проверь логические противоречия. Укажи несовместимые утверждения или сообщи, что явных противоречий нет."); break;
            case WritingMode.Explain: steps.Add("Объясни смысл формулировки простыми словами без новых условий."); break;
        }
        if (Mode != WritingMode.Compose)
            steps.Add("Работай с выбранным вариантом, если он есть, иначе с текстом сообщения.");
        if (Style == WritingStyle.Official) steps.Add("Стиль официальный.");
        if (Style == WritingStyle.Neutral) steps.Add("Стиль нейтральный.");
        if (Style == WritingStyle.Polite) steps.Add("Стиль вежливый деловой.");
        if (Length == WritingLength.Short) steps.Add("До одного предложения.");
        if (Length == WritingLength.Medium) steps.Add("До трёх предложений.");
        if (Length == WritingLength.Detailed) steps.Add("Ответь подробно, до пяти предложений.");
        if (Language == WritingLanguage.Belarusian) steps.Add("Ответь на белорусском языке.");
        if (Language == WritingLanguage.Russian) steps.Add("Ответь на русском языке.");
        if (Count > 1) steps.Add(index switch
        {
            0 => "Начни с главной мысли.",
            1 => "Измени порядок изложения.",
            _ => "Используй другую лексику."
        });
        return steps.Count == 0 ? "" : "\n\nЗадача Гостіка. " + string.Join(" ", steps);
    }

    public static string Hint(string label, TextGenerationKind kind)
    {
        var name = label.ToLowerInvariant();
        if (name.Contains("причин") || name.Contains("основани"))
            return "Укажите причину и её связь с событием. Если есть подтверждение, упомяните его.";
        if (name.Contains("просьб") || name.Contains("прошу"))
            return "Укажите, какое действие требуется и в какой срок.";
        if (name.Contains("уведомлен"))
            return "Укажите, что изменилось и когда изменение вступает в силу.";
        return kind == TextGenerationKind.Explanation
            ? "Опишите событие, время и причину. Не указывайте ФИО."
            : $"Для поля «{label}» укажите цель документа и существенные факты без личных данных.";
    }
}
