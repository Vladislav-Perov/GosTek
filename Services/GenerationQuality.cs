using System.Text.RegularExpressions;

namespace GosTek.Services;

// Все проверки выполняются до восстановления реквизитов. Сообщения об ошибках не цитируют ввод.
internal static class GenerationQuality
{
    private static Regex Pattern(string expression) => new(expression,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static readonly Regex Vague = Pattern(
        @"^\s*(?:помоги(?:те)?\s+)?(?:мне\s+)?(?:(?:напиши(?:те)?|написать|составь(?:те)?|составить|сделай(?:те)?|сделать|подготовь(?:те)?|подготовить|нуж(?:на|но|ен))\s+)?(?:мне\s+)?(?:объяснительную|объяснительная|заявление|текст|документ)(?:\s+записк[уа])?[\s.!?]*$");
    private static readonly Regex MissingCause = Pattern(
        @"^(?:я\s+)?(?:опоздал[аи]?|пропустил[аи]?|отсутствовал[аи]?)(?:\s+на)?(?:\s+(?:урок|занятие|занятия|работу|работе|лекцию|пару))?(?:\s+на\s+\d+\s+минут[уы]?)?[\s.!?]*$");
    private static readonly Regex Mask = Pattern(@"\[[^\[\]\r\n]+\]");
    private static readonly Regex PersonalQuestion = Pattern(
        @"\b(?:фио|ф\.\s*и\.\s*о|фамили\p{L}*|отчеств\p{L}*|паспорт\p{L}*|номер\s+телефона|адрес\s+проживания|электронн\p{L}*\s+почт\p{L}*)\b");
    private static readonly Regex Facts = Pattern(
        @"\d+(?:[.,:/\-–]\d+)*|\b(?:сегодня|вчера|завтра|позавчера|послезавтра|январ[ья]|феврал[ья]|марта?|апрел[ья]|ма[йя]|июн[ья]|июл[ья]|августа?|сентябр[ья]|октябр[ья]|ноябр[ья]|декабр[ья])\b");
    private static readonly Regex Limit = Pattern(
        @"\b(?:(?:(?<exact>ровно)|до|не более|максимум|в)\s+)?(?<n>[0-9]{1,4}|одно|одно[йм]|одним|одного|два|двух|двумя|три|трёх|трех|пять|пяти|десять|десяти)\s+(?<unit>слов(?:о|а|ах|ами)?|предложени(?:е|я|й|ем|ях|ями)|символ(?:а|ов)?|знак(?:а|ов)?)\b");
    private static readonly Regex Word = Pattern(@"\[[^\[\]\r\n]+\]|\d+(?:[.,:/\-]\d+)*|[\p{L}\d]+(?:[-‑][\p{L}\d]+)*");
    private static readonly Regex SentenceBreak = Pattern(@"[.!?]+(?:\s+|$)");
    private static readonly Regex Salutation = Pattern(
        @"(?:уважаем\p{L}*|здравствуй\p{L}*|добрый день|дорог\p{L}*)[,\s]+(?:\[EMAIL_\d+\]|\S+@\S+)");
    private static readonly Regex Informal = Pattern(
        @"(?:\b(?:привет|приветик|сорян|короче|плиз|окей|спс|ребята|извиняюсь)\b|^#{1,6}\s|\*\*|!!!)");
    private static readonly Regex Shorten = Pattern(@"\b(?:сократ\p{L}*|короче|кратко|shorten)\b");
    private static readonly Regex Negative = Pattern(@"\b(?:не|нет|нельзя)\b");
    private static readonly Regex NegatedWord = Pattern(@"\bне\s+(?<word>\p{L}{3,})\b");
    private static readonly Regex CalendarDate = Pattern(
        @"\b(?<day>\d{1,2})\s+(?<month>января|февраля|марта|апреля|мая|июня|июля|августа|сентября|октября|ноября|декабря)\b(?:\s+(?<year>\d{4})\b)?");
    private static readonly Regex Measurement = Pattern(
        @"\b(\d+(?:[.,]\d+)?)\s*(мин(?:ут\p{L}*)?|час\p{L}*|ч|дней|день|дня|руб\p{L}*|процент\p{L}*|километр\p{L}*|км|метр\p{L}*)\b");
    private static readonly Regex Reason = Pattern(@"\b(?:из[-‑ ]за|по причине|в связи с|ввиду|вследствие|потому что)\s+(?<cause>[^.!?;\n]+)");
    private static readonly Regex Repetition = Pattern(@"\b([\p{L}]{3,})\s+\1\b|задержал\p{L}*[^.!?]{0,80}привел[оаи]?\s+к\s+опозданию");
    private static readonly Regex RequestApology = Pattern(@"\b(?:добавь|включи|напиши)\s+извинени");
    private static readonly Regex RequestPromise = Pattern(@"\b(?:добавь|включи|напиши)\s+(?:обещани|обязательств)");
    private static readonly Regex NewName = new(
        @"(?<![\p{L}])\p{Lu}\p{Ll}{2,}(?:-\p{Lu}\p{Ll}+)?\b", RegexOptions.None, TimeSpan.FromMilliseconds(250));
    private static readonly string[] Circumstances =
        ["болезн", "забол", "авари", "поломк", "пробк", "гололёд", "семейн", "госпитализ", "неисправн", "работаю", "должност"];
    private static readonly string[] Commitments = ["обязуюсь", "обещаю", "гарантирую", "впредь", "готов принять меры"];
    private static readonly string[] Apologies = ["приношу извинения", "прошу прощения", "извините"];

    public static string? Clarify(GenerationRequest request)
    {
        if (request.PreviousText is not null || request.Mode != Models.WritingMode.Compose)
            return null;
        var message = (request.OriginalMessage ?? request.Message).Trim();
        if (Vague.IsMatch(message))
            return request.Kind == "explanation" ? "Что произошло?" : "О чём должен быть текст документа?";
        return request.Kind == "explanation" && MissingCause.IsMatch(message)
            ? "По какой причине это произошло?" : null;
    }

    public static void ValidateQuestion(GenerationRequest request, string question)
    {
        var source = Mask.Replace((request.OriginalMessage ?? request.Message) + "\n" + request.PreviousText, " ");
        var fragment = Mask.Replace(question, " ");
        if (question.Count(c => c == '?') > 1 || PersonalQuestion.IsMatch(question) ||
            !Tokens(Facts, fragment).IsSubsetOf(Tokens(Facts, source)) ||
            !Dates(fragment).IsSubsetOf(Dates(source)))
            throw new AiAssistantException("Уточнение не подходит для документа. Опишите событие и цель без личных данных.");
    }

    public static void Validate(GenerationRequest request, string text)
    {
        if (Salutation.IsMatch(text))
            throw new AiAssistantException("Помощник использовал почту как обращение. Попросите написать текст без обращения.");
        if (Informal.IsMatch(text))
            throw new AiAssistantException("Ответ не соответствует деловому стилю. Попросите нейтральную формулировку.");

        var instruction = Limit.Replace(request.OriginalMessage ?? request.Message, " ");
        var source = Mask.Replace(instruction + "\n" + request.PreviousText, " ");
        var fragment = Mask.Replace(text, " ");
        var facts = Tokens(Facts, source);
        var generated = Tokens(Facts, fragment);
        if (!generated.IsSubsetOf(facts) || !Dates(fragment).IsSubsetOf(Dates(source)))
            throw new AiAssistantException("В ответе появились новые числа или даты. Уточните исходные данные.");
        if (!Measurements(fragment).IsSubsetOf(Measurements(source)))
            throw new AiAssistantException("Изменились единицы измерения. Уточните количество и единицы.");
        if (request.Mode is Models.WritingMode.Proofread or Models.WritingMode.Formalize)
        {
            var original = request.PreviousText ?? request.OriginalMessage ?? request.Message;
            var plain = Mask.Replace(original, " ");
            if (!Tokens(Facts, plain).IsSubsetOf(generated) ||
                !Dates(plain).IsSubsetOf(Dates(fragment)) ||
                !Measurements(plain).IsSubsetOf(Measurements(fragment)) ||
                !Tokens(Mask, original).SetEquals(Tokens(Mask, text)) ||
                Negative.IsMatch(plain) != Negative.IsMatch(fragment) || LostNegation(plain, fragment))
                throw new AiAssistantException("При правке изменились реквизиты, числа или отрицание. Исходный текст сохранён. Повторите запрос.");
        }
        if (HasNewName(fragment, source))
            throw new AiAssistantException("В ответе появилось возможное имя или название. Уточните, кого следует указать.");
        bool Added(string phrase) => Contains(fragment, phrase) && !Contains(source, phrase);
        if (Circumstances.Any(Added) || Reason.Matches(fragment).Any(match =>
            !SharesReason(match.Groups["cause"].Value, source)))
            throw new AiAssistantException("В ответе появились новые обстоятельства. Укажите точную причину события.");
        if ((Commitments.Any(Added) && !RequestPromise.IsMatch(request.Message)) ||
            (Apologies.Any(Added) && !RequestApology.IsMatch(request.Message)))
            throw new AiAssistantException("В ответе появились незапрошенные извинения или обязательства. Уточните формулировку.");

        if (request.PreviousText is null && LostNegation(source, fragment))
            throw new AiAssistantException("В ответе могло исчезнуть отрицание. Проверьте исходную формулировку.");

        var sentences = SentenceBreak.Split(text).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
        if (sentences.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sentences.Length ||
            Repetition.IsMatch(text))
            throw new AiAssistantException("В варианте повторяется одна и та же мысль. Попросите переформулировать текст.");

        foreach (Match limit in Limit.Matches(request.Message))
        {
            var n = ParseCount(limit.Groups["n"].Value.ToLowerInvariant());
            var unit = limit.Groups["unit"].Value.ToLowerInvariant();
            int actual = unit.StartsWith("слов", StringComparison.Ordinal) ? Word.Count(text)
                : unit.StartsWith("предложени", StringComparison.Ordinal) ? sentences.Length : text.Length;
            if (actual > n || (limit.Groups["exact"].Success && actual != n))
                throw new AiAssistantException("Ответ не соответствует заданному объёму. Повторите запрос или измените ограничение.");
        }

        if (request.PreviousText is { } last && Shorten.IsMatch(request.Message))
        {
            if (text.Length >= last.Length)
                throw new AiAssistantException("Вариант не стал короче. Укажите желаемое количество слов.");
            if (!Tokens(Facts, Mask.Replace(last, " ")).IsSubsetOf(generated) ||
                !Measurements(last).IsSubsetOf(Measurements(fragment)) ||
                Negative.IsMatch(last) != Negative.IsMatch(fragment) ||
                Reason.Matches(last).Any(match => !SharesReason(match.Groups["cause"].Value, fragment)))
                throw new AiAssistantException("При сокращении могли потеряться условия, причина или числовые данные. Уточните правку.");
        }
    }

    private static bool SharesReason(string reason, string other)
    {
        var terms = Word.Matches(reason).Select(m => m.Value).Where(term => term.Length >= 4).ToList();
        return terms.Count == 0 || terms.Any(term => Contains(other, term[..Math.Min(5, term.Length)]));
    }

    private static bool HasNewName(string text, string source)
    {
        foreach (Match name in NewName.Matches(text))
        {
            if (Contains(source, name.Value))
                continue;
            var preceding = text.AsSpan(0, name.Index).TrimEnd();
            if (!preceding.IsEmpty && preceding[^1] is not ('.' or '!' or '?'))
                return true;
        }
        return false;
    }

    private static HashSet<string> Tokens(Regex regex, string value) =>
        regex.Matches(value).Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool LostNegation(string source, string fragment)
    {
        var negated = NegatedWord.Matches(source).Select(m => m.Groups["word"].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (negated.Count == 0) return false;
        negated.ExceptWith(NegatedWord.Matches(fragment).Select(m => m.Groups["word"].Value));
        return negated.Overlaps(Word.Matches(fragment).Select(m => m.Value));
    }

    private static HashSet<string> Dates(string text) => CalendarDate.Matches(text)
        .Select(m => $"{m.Groups["day"].Value} {m.Groups["month"].Value} {m.Groups["year"].Value}")
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> Measurements(string text) => Measurement.Matches(text)
        .Select(match =>
        {
            var unit = match.Groups[2].Value.ToLowerInvariant();
            return match.Groups[1].Value + (unit[0] switch
            {
                'д' => "день",
                'к' => "км",
                'ч' => "час",
                _ => unit[..3]
            });
        }).ToHashSet();

    private static bool Contains(string text, string token) =>
        text.Contains(token, StringComparison.OrdinalIgnoreCase);

    private static int ParseCount(string value) => value switch
    {
        "одно" or "одной" or "одном" or "одним" or "одного" => 1,
        "два" or "двух" or "двумя" => 2,
        "три" or "трёх" or "трех" => 3,
        "пять" or "пяти" => 5,
        "десять" or "десяти" => 10,
        _ => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
    };
}
