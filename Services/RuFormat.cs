/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Форматирование чисел, склонение русских существительных и человекочитаемые размеры файлов
 * СОДЕРЖИМОЕ: RuFormat
 * ЗАВИСИМОСТИ: System.Globalization
 * ==============================================================================
 */
using System.Globalization;
using System.Text;

namespace GosTek.Services;

/// <summary>Падеж для автоматического склонения ФИО в шаблонах.</summary>
public enum FioCase
{
    Nominative,
    Genitive,
    Dative,
    Accusative,
    Instrumental,
    Prepositional
}

/// <summary>Числа, склонения существительных и падежное склонение ФИО.</summary>
public static class RuFormat
{
    /// <summary>Число с запятой, без лишних нулей: 1,5; 14; 2,5.</summary>
    public static string Number(double value, int maxDecimals = 1)
    {
        var format = maxDecimals <= 0 ? "0" : "0." + new string('#', maxDecimals);
        return value.ToString(format, CultureInfo.InvariantCulture).Replace('.', ',');
    }

    /// <summary>Форматирование вещественного числа в строку.</summary>
    public static string Double(double value, int maxDecimals = 2)
        => Number(value, maxDecimals);

    /// <summary>Безопасный парсинг вещественного числа с поддержкой точки и запятой.</summary>
    public static double ParseDouble(string? text, double fallback = 0.0)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;

        var cleaned = text.Trim().Replace(',', '.');
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out double val)
            ? val
            : fallback;
    }

    /// <summary>Склонение по числу: Plural(1, "страница", "страницы", "страниц").</summary>
    public static string Plural(int n, string one, string few, string many)
    {
        int mod100 = Math.Abs(n) % 100;
        int mod10 = mod100 % 10;

        if (mod100 is >= 11 and <= 14)
            return many;

        return mod10 switch {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many,
        };
    }

    /// <summary>«42 страницы».</summary>
    public static string Count(int n, string one, string few, string many)
        => $"{n} {Plural(n, one, few, many)}";

    /// <summary>Размер файла: «48 КБ», «1,2 МБ».</summary>
    public static string FileSize(long bytes)
        => bytes switch {
            < 1024 => $"{bytes} Б",
            < 1024 * 1024 => $"{Math.Max(1, bytes / 1024)} КБ",
            _ => $"{Number(bytes / 1024.0 / 1024.0)} МБ",
        };

    // ===================================================================
    //  СКЛОНЕНИЕ ФИО ПО ПАДЕЖАМ
    // ===================================================================

    private static readonly HashSet<string> MaleFirstNamesEndingInVowel = new(StringComparer.OrdinalIgnoreCase)
    {
        "илья", "никита", "лука", "фома", "кузьма", "савва", "данила", "гаврила", "ерема", "ерёма", "мина", "сила"
    };

    private static readonly HashSet<string> FemaleFirstNamesEndingInSoftSign = new(StringComparer.OrdinalIgnoreCase)
    {
        "любовь", "нинель", "ассоль", "рахиль", "юдифь", "руфь", "эсфирь", "гизель"
    };

    private static readonly HashSet<string> IndeclinableEndings = new(StringComparer.OrdinalIgnoreCase)
    {
        "о", "е", "и", "у", "ю", "э"
    };

    private static readonly Dictionary<string, string> MaleFirstNameExceptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["пётр"] = "петр",
        ["петр"] = "петр",
        ["павел"] = "павл",
        ["лев"] = "льв",
    };

    private enum FioWordRole { Surname, FirstName, Patronymic, Initials }

    /// <summary>Распознаёт директиву падежа из тега шаблона (например, «род», «дат», «твор»).</summary>
    public static bool TryParseFioCase(string? directive, out FioCase fioCase)
    {
        fioCase = FioCase.Nominative;
        if (string.IsNullOrWhiteSpace(directive))
            return false;

        switch (directive.Trim().ToLowerInvariant())
        {
            case "им":
            case "именительный":
            case "nom":
                fioCase = FioCase.Nominative;
                return true;
            case "род":
            case "р":
            case "р.п.":
            case "родительный":
            case "кого":
            case "gen":
                fioCase = FioCase.Genitive;
                return true;
            case "дат":
            case "д":
            case "д.п.":
            case "дательный":
            case "кому":
            case "dat":
                fioCase = FioCase.Dative;
                return true;
            case "вин":
            case "в":
            case "в.п.":
            case "винительный":
            case "acc":
                fioCase = FioCase.Accusative;
                return true;
            case "твор":
            case "т":
            case "т.п.":
            case "творительный":
            case "кем":
            case "ins":
                fioCase = FioCase.Instrumental;
                return true;
            case "пред":
            case "п":
            case "п.п.":
            case "предложный":
            case "о ком":
            case "prep":
                fioCase = FioCase.Prepositional;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Склоняет русские и белорусские ФИО (2–3 слова, с отчеством или инициалами) в указанный падеж.
    /// Учитывает пол, двойные фамилии через дефис и несклоняемые фамилии (-ко, -их/-ых, -о, женские на согласную).
    /// </summary>
    public static string DeclineFio(string? fullName, FioCase targetCase)
    {
        if (string.IsNullOrWhiteSpace(fullName) || targetCase == FioCase.Nominative)
            return fullName ?? "";

        var tokens = fullName.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return fullName.Trim();

        var roles = ClassifyTokens(tokens);
        bool isFemale = DetectFemale(tokens, roles);

        var declined = new string[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            declined[i] = roles[i] switch
            {
                FioWordRole.Initials => tokens[i],
                FioWordRole.Patronymic => DeclineComposite(tokens[i], word => DeclinePatronymic(word, isFemale, targetCase)),
                FioWordRole.FirstName => DeclineComposite(tokens[i], word => DeclineFirstName(word, isFemale, targetCase)),
                _ => DeclineComposite(tokens[i], word => DeclineSurname(word, isFemale, targetCase)),
            };
        }

        return string.Join(" ", declined);
    }

    private static FioWordRole[] ClassifyTokens(string[] tokens)
    {
        var roles = new FioWordRole[tokens.Length];
        var nonInitialIndices = new List<int>();
        for (int i = 0; i < tokens.Length; i++)
        {
            if (IsInitialsToken(tokens[i]))
            {
                roles[i] = FioWordRole.Initials;
            }
            else
            {
                nonInitialIndices.Add(i);
            }
        }

        if (nonInitialIndices.Count == 1)
        {
            int idx = nonInitialIndices[0];
            if (LooksLikePatronymic(tokens[idx]))
                roles[idx] = FioWordRole.Patronymic;
            else if (tokens.Length > 1 || LooksLikeSurname(tokens[idx]))
                roles[idx] = FioWordRole.Surname;
            else
                roles[idx] = FioWordRole.FirstName;
            return roles;
        }

        if (nonInitialIndices.Count == 2)
        {
            int i0 = nonInitialIndices[0];
            int i1 = nonInitialIndices[1];
            if (LooksLikePatronymic(tokens[i1]))
            {
                roles[i0] = FioWordRole.FirstName;
                roles[i1] = FioWordRole.Patronymic;
            }
            else if (!LooksLikeSurname(tokens[i0]) && LooksLikeSurname(tokens[i1]))
            {
                roles[i0] = FioWordRole.FirstName;
                roles[i1] = FioWordRole.Surname;
            }
            else
            {
                roles[i0] = FioWordRole.Surname;
                roles[i1] = FioWordRole.FirstName;
            }
            return roles;
        }

        if (nonInitialIndices.Count >= 3)
        {
            int i0 = nonInitialIndices[0];
            int i1 = nonInitialIndices[1];
            int i2 = nonInitialIndices[2];
            if (LooksLikePatronymic(tokens[i1]) && !LooksLikePatronymic(tokens[i2]))
            {
                // Имя Отчество Фамилия
                roles[i0] = FioWordRole.FirstName;
                roles[i1] = FioWordRole.Patronymic;
                roles[i2] = FioWordRole.Surname;
            }
            else
            {
                // Фамилия Имя Отчество
                roles[i0] = FioWordRole.Surname;
                roles[i1] = FioWordRole.FirstName;
                roles[i2] = FioWordRole.Patronymic;
            }
            for (int k = 3; k < nonInitialIndices.Count; k++)
                roles[nonInitialIndices[k]] = FioWordRole.Surname;
        }

        return roles;
    }

    private static bool IsInitialsToken(string token)
    {
        var trimmed = token.Trim();
        if (trimmed.Length is < 2 or > 6 || !trimmed.Contains('.'))
            return false;

        var parts = trimmed.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length is >= 1 and <= 2 && parts.All(p => p.Length == 1 && char.IsLetter(p[0]));
    }

    private static bool LooksLikePatronymic(string word)
    {
        var l = word.Trim().ToLowerInvariant();
        return l.EndsWith("ович", StringComparison.Ordinal)
            || l.EndsWith("евич", StringComparison.Ordinal)
            || l.EndsWith("ич", StringComparison.Ordinal) && l.Length > 4
            || l.EndsWith("овна", StringComparison.Ordinal)
            || l.EndsWith("евна", StringComparison.Ordinal)
            || l.EndsWith("ична", StringComparison.Ordinal)
            || l.EndsWith("инична", StringComparison.Ordinal);
    }

    private static bool LooksLikeSurname(string word)
    {
        var lastPart = word.Split('-')[^1].Trim().ToLowerInvariant();
        string[] suffixes =
        {
            "ов", "ова", "ев", "ева", "ёв", "ёва", "ин", "ина", "ын", "ына",
            "ский", "ская", "цкий", "цкая", "ой", "ая", "ко", "их", "ых",
            "ук", "юк", "ик", "ёнок", "енок", "онок", "ец", "ич"
        };
        return suffixes.Any(s => lastPart.EndsWith(s, StringComparison.Ordinal) && lastPart.Length > s.Length + 1);
    }

    private static bool DetectFemale(string[] tokens, FioWordRole[] roles)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            if (roles[i] == FioWordRole.Patronymic)
            {
                var p = tokens[i].Trim().ToLowerInvariant();
                if (p.EndsWith("на", StringComparison.Ordinal))
                    return true;
                if (p.EndsWith("ич", StringComparison.Ordinal))
                    return false;
            }
        }

        for (int i = 0; i < tokens.Length; i++)
        {
            if (roles[i] == FioWordRole.FirstName)
            {
                var fn = tokens[i].Trim().ToLowerInvariant();
                if (MaleFirstNamesEndingInVowel.Contains(fn))
                    return false;
                if (FemaleFirstNamesEndingInSoftSign.Contains(fn))
                    return true;
                if (fn.EndsWith("а", StringComparison.Ordinal) || fn.EndsWith("я", StringComparison.Ordinal))
                    return true;
                return false;
            }
        }

        for (int i = 0; i < tokens.Length; i++)
        {
            if (roles[i] == FioWordRole.Surname)
            {
                var sn = tokens[i].Split('-')[^1].Trim().ToLowerInvariant();
                if (sn.EndsWith("ова", StringComparison.Ordinal) ||
                    sn.EndsWith("ева", StringComparison.Ordinal) ||
                    sn.EndsWith("ёва", StringComparison.Ordinal) ||
                    sn.EndsWith("ина", StringComparison.Ordinal) ||
                    sn.EndsWith("ына", StringComparison.Ordinal) ||
                    sn.EndsWith("ская", StringComparison.Ordinal) ||
                    sn.EndsWith("цкая", StringComparison.Ordinal) ||
                    sn.EndsWith("ая", StringComparison.Ordinal) ||
                    sn.EndsWith("яя", StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }

    private static string DeclineComposite(string word, Func<string, string> decliner)
    {
        if (!word.Contains('-'))
            return ApplyWordCasing(word, decliner(word));

        var parts = word.Split('-');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
                parts[i] = ApplyWordCasing(parts[i], decliner(parts[i]));
        }
        return string.Join("-", parts);
    }

    private static string ApplyWordCasing(string original, string declined)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(declined))
            return declined;

        bool allUpper = original.All(c => !char.IsLetter(c) || char.IsUpper(c));
        if (allUpper)
            return declined.ToUpper(CultureInfo.GetCultureInfo("ru-RU"));

        if (char.IsUpper(original[0]))
            return char.ToUpper(declined[0], CultureInfo.GetCultureInfo("ru-RU")) + declined[1..].ToLower(CultureInfo.GetCultureInfo("ru-RU"));

        return declined.ToLower(CultureInfo.GetCultureInfo("ru-RU"));
    }

    private static string DeclinePatronymic(string word, bool isFemale, FioCase c)
    {
        var l = word.ToLowerInvariant();
        if (!isFemale)
        {
            if (l.EndsWith("ович", StringComparison.Ordinal) || l.EndsWith("евич", StringComparison.Ordinal))
            {
                return c switch
                {
                    FioCase.Genitive => l + "а",
                    FioCase.Dative => l + "у",
                    FioCase.Accusative => l + "а",
                    FioCase.Instrumental => l + "ем",
                    FioCase.Prepositional => l + "е",
                    _ => l
                };
            }
            if (l.EndsWith("ич", StringComparison.Ordinal))
            {
                return c switch
                {
                    FioCase.Genitive => l + "а",
                    FioCase.Dative => l + "у",
                    FioCase.Accusative => l + "а",
                    FioCase.Instrumental => l + "ом",
                    FioCase.Prepositional => l + "е",
                    _ => l
                };
            }
            return l;
        }

        if (l.EndsWith("на", StringComparison.Ordinal) && l.Length > 2)
        {
            var stem = l[..^1];
            return c switch
            {
                FioCase.Genitive => stem + "ы",
                FioCase.Dative => stem + "е",
                FioCase.Accusative => stem + "у",
                FioCase.Instrumental => stem + "ой",
                FioCase.Prepositional => stem + "е",
                _ => l
            };
        }

        return l;
    }

    private static string DeclineFirstName(string word, bool isFemale, FioCase c)
    {
        var l = word.ToLowerInvariant();
        if (l.Length < 2)
            return l;

        // Несклоняемые заимствованные имена
        if (IndeclinableEndings.Contains(l[^1].ToString()))
            return l;

        if (!isFemale)
        {
            if (MaleFirstNameExceptions.TryGetValue(l, out var excStem))
            {
                return c switch
                {
                    FioCase.Genitive => excStem + "а",
                    FioCase.Dative => excStem + "у",
                    FioCase.Accusative => excStem + "а",
                    FioCase.Instrumental => excStem + "ом",
                    FioCase.Prepositional => excStem + "е",
                    _ => l
                };
            }

            if (l.EndsWith("ий", StringComparison.Ordinal))
            {
                var stem = l[..^1];
                return c switch
                {
                    FioCase.Genitive => stem + "я",
                    FioCase.Dative => stem + "ю",
                    FioCase.Accusative => stem + "я",
                    FioCase.Instrumental => stem + "ем",
                    FioCase.Prepositional => stem + "и",
                    _ => l
                };
            }

            if (l.EndsWith("й", StringComparison.Ordinal) || l.EndsWith("ь", StringComparison.Ordinal))
            {
                var stem = l[..^1];
                return c switch
                {
                    FioCase.Genitive => stem + "я",
                    FioCase.Dative => stem + "ю",
                    FioCase.Accusative => stem + "я",
                    FioCase.Instrumental => stem + "ем",
                    FioCase.Prepositional => stem + "е",
                    _ => l
                };
            }

            if (l.EndsWith("а", StringComparison.Ordinal) || l.EndsWith("я", StringComparison.Ordinal))
                return DeclineFirstDeclensionNoun(l, c);

            if (IsConsonant(l[^1]))
            {
                var ins = IsSibilantOrTs(l[^1]) ? "ем" : "ом";
                return c switch
                {
                    FioCase.Genitive => l + "а",
                    FioCase.Dative => l + "у",
                    FioCase.Accusative => l + "а",
                    FioCase.Instrumental => l + ins,
                    FioCase.Prepositional => l + "е",
                    _ => l
                };
            }

            return l;
        }

        // Женские имена
        if (l.EndsWith("ия", StringComparison.Ordinal))
        {
            var stem = l[..^1];
            return c switch
            {
                FioCase.Genitive => stem + "и",
                FioCase.Dative => stem + "и",
                FioCase.Accusative => stem + "ю",
                FioCase.Instrumental => stem + "ей",
                FioCase.Prepositional => stem + "и",
                _ => l
            };
        }

        if (l.EndsWith("ья", StringComparison.Ordinal))
        {
            var stem = l[..^1];
            return c switch
            {
                FioCase.Genitive => stem + "и",
                FioCase.Dative => stem + "е",
                FioCase.Accusative => stem + "ю",
                FioCase.Instrumental => stem + "ей",
                FioCase.Prepositional => stem + "е",
                _ => l
            };
        }

        if (l.EndsWith("ь", StringComparison.Ordinal))
        {
            if (FemaleFirstNamesEndingInSoftSign.Contains(l))
            {
                var stem = l[..^1];
                return c switch
                {
                    FioCase.Genitive => stem + "и",
                    FioCase.Dative => stem + "и",
                    FioCase.Accusative => l,
                    FioCase.Instrumental => l + "ю",
                    FioCase.Prepositional => stem + "и",
                    _ => l
                };
            }
            return l;
        }

        if (l.EndsWith("а", StringComparison.Ordinal) || l.EndsWith("я", StringComparison.Ordinal))
            return DeclineFirstDeclensionNoun(l, c);

        return l;
    }

    private static string DeclineSurname(string word, bool isFemale, FioCase c)
    {
        var l = word.ToLowerInvariant();
        if (l.Length < 2)
            return l;

        // Несклоняемые фамилии (-о, -ко, -е, -и, -у, -ю, -э, -их, -ых)
        if (IndeclinableEndings.Contains(l[^1].ToString()) ||
            l.EndsWith("их", StringComparison.Ordinal) ||
            l.EndsWith("ых", StringComparison.Ordinal))
            return l;

        // Притяжательные и адъективные фамилии
        if (!isFemale)
        {
            if (l.EndsWith("ов", StringComparison.Ordinal) ||
                l.EndsWith("ев", StringComparison.Ordinal) ||
                l.EndsWith("ёв", StringComparison.Ordinal) ||
                l.EndsWith("ин", StringComparison.Ordinal) ||
                l.EndsWith("ын", StringComparison.Ordinal))
            {
                return c switch
                {
                    FioCase.Genitive => l + "а",
                    FioCase.Dative => l + "у",
                    FioCase.Accusative => l + "а",
                    FioCase.Instrumental => l + "ым",
                    FioCase.Prepositional => l + "е",
                    _ => l
                };
            }

            if (l.EndsWith("ский", StringComparison.Ordinal) ||
                l.EndsWith("цкий", StringComparison.Ordinal) ||
                l.EndsWith("ый", StringComparison.Ordinal) ||
                l.EndsWith("ой", StringComparison.Ordinal))
            {
                var stem = l[..^2];
                return c switch
                {
                    FioCase.Genitive => stem + "ого",
                    FioCase.Dative => stem + "ому",
                    FioCase.Accusative => stem + "ого",
                    FioCase.Instrumental => stem + "ым",
                    FioCase.Prepositional => stem + "ом",
                    _ => l
                };
            }

            if (l.EndsWith("ий", StringComparison.Ordinal))
            {
                var stem = l[..^2];
                bool soft = stem.EndsWith("н", StringComparison.Ordinal);
                return c switch
                {
                    FioCase.Genitive => stem + (soft ? "его" : "ого"),
                    FioCase.Dative => stem + (soft ? "ему" : "ому"),
                    FioCase.Accusative => stem + (soft ? "его" : "ого"),
                    FioCase.Instrumental => stem + "им",
                    FioCase.Prepositional => stem + (soft ? "ем" : "ом"),
                    _ => l
                };
            }

            if (l.EndsWith("ец", StringComparison.Ordinal) && l.Length > 4)
            {
                var stem = l[..^2] + "ц";
                return c switch
                {
                    FioCase.Genitive => stem + "а",
                    FioCase.Dative => stem + "у",
                    FioCase.Accusative => stem + "а",
                    FioCase.Instrumental => stem + "ем",
                    FioCase.Prepositional => stem + "е",
                    _ => l
                };
            }

            if (l.EndsWith("ь", StringComparison.Ordinal))
            {
                var stem = l[..^1];
                return c switch
                {
                    FioCase.Genitive => stem + "я",
                    FioCase.Dative => stem + "ю",
                    FioCase.Accusative => stem + "я",
                    FioCase.Instrumental => stem + "ем",
                    FioCase.Prepositional => stem + "е",
                    _ => l
                };
            }

            if (l.EndsWith("а", StringComparison.Ordinal) || l.EndsWith("я", StringComparison.Ordinal))
                return DeclineFirstDeclensionNoun(l, c);

            if (IsConsonant(l[^1]))
            {
                var ins = IsSibilantOrTs(l[^1]) ? "ем" : "ом";
                return c switch
                {
                    FioCase.Genitive => l + "а",
                    FioCase.Dative => l + "у",
                    FioCase.Accusative => l + "а",
                    FioCase.Instrumental => l + ins,
                    FioCase.Prepositional => l + "е",
                    _ => l
                };
            }

            return l;
        }

        // Женские фамилии: на согласную и -ь не склоняются!
        if (IsConsonant(l[^1]) || l.EndsWith("ь", StringComparison.Ordinal))
            return l;

        if (l.EndsWith("ова", StringComparison.Ordinal) ||
            l.EndsWith("ева", StringComparison.Ordinal) ||
            l.EndsWith("ёва", StringComparison.Ordinal) ||
            l.EndsWith("ина", StringComparison.Ordinal) ||
            l.EndsWith("ына", StringComparison.Ordinal))
        {
            var stem = l[..^1];
            return c switch
            {
                FioCase.Genitive => stem + "ой",
                FioCase.Dative => stem + "ой",
                FioCase.Accusative => stem + "у",
                FioCase.Instrumental => stem + "ой",
                FioCase.Prepositional => stem + "ой",
                _ => l
            };
        }

        if (l.EndsWith("ая", StringComparison.Ordinal) || l.EndsWith("яя", StringComparison.Ordinal))
        {
            var stem = l[..^2];
            bool soft = l.EndsWith("яя", StringComparison.Ordinal);
            string end = soft ? "ей" : "ой";
            return c switch
            {
                FioCase.Genitive => stem + end,
                FioCase.Dative => stem + end,
                FioCase.Accusative => stem + (soft ? "юю" : "ую"),
                FioCase.Instrumental => stem + end,
                FioCase.Prepositional => stem + end,
                _ => l
            };
        }

        if (l.EndsWith("а", StringComparison.Ordinal) || l.EndsWith("я", StringComparison.Ordinal))
            return DeclineFirstDeclensionNoun(l, c);

        return l;
    }

    private static string DeclineFirstDeclensionNoun(string l, FioCase c)
    {
        var stem = l[..^1];
        char lastStem = stem.Length > 0 ? stem[^1] : '\0';
        bool isYa = l[^1] == 'я';
        string gen = isYa || IsVelarOrSibilant(lastStem) ? "и" : "ы";
        string ins = isYa || IsSibilantOrTs(lastStem) ? "ей" : "ой";
        return c switch
        {
            FioCase.Genitive => stem + gen,
            FioCase.Dative => stem + "е",
            FioCase.Accusative => stem + (isYa ? "ю" : "у"),
            FioCase.Instrumental => stem + ins,
            FioCase.Prepositional => stem + "е",
            _ => l
        };
    }

    private static bool IsVelarOrSibilant(char c) => c is 'г' or 'к' or 'х' or 'ж' or 'ш' or 'ч' or 'щ';
    private static bool IsSibilantOrTs(char c) => c is 'ж' or 'ш' or 'ч' or 'щ' or 'ц';
    private static bool IsConsonant(char c) => c is >= 'а' and <= 'я' && c is not ('а' or 'е' or 'ё' or 'и' or 'о' or 'у' or 'ы' or 'э' or 'ю' or 'я' or 'ь' or 'ъ' or 'й');
}
