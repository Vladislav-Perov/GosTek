using System.Globalization;

namespace GosTek.Models;

public static class OfficialForms
{
    public const string Category = "Госбланки";
    public const string ExtractId = "official-mns-18-17-1";
    public const string ExtractAsset = "official_mns_extract_18_17_1.docx";

    private static readonly Uri MnsSite = new("https://nalog.gov.by/");

    public static IReadOnlyList<TemplateItem> Items { get; } = Array.AsReadOnly(new[]
    {
        new TemplateItem(
            ExtractId,
            "Заявление о выдаче выписки из данных налогового учёта",
            "МНС, процедура 18.17-1 · Заполнить DOCX",
            Category,
            OriginalDocument: new Uri(MnsSite, "upload/iblock/029/forxce1xaopy9794h6h83laentlhp5df/Процедура 18.17-1.docx")),
        new TemplateItem(
            "official-mns-tax-refund",
            "Заявление о зачёте или возврате налогов, сборов и пеней",
            "МНС · Скачать XLS",
            Category,
            OriginalDocument: new Uri(MnsSite, "upload/iblock/e4c/5lq5q1h1pkks5f2wosczifvg01ciuurk/Заявление о зачете (возврате) сумм налогов, сборов (пошлин), пеней.XLS")),
        new TemplateItem(
            "official-mns-single-tax-notice",
            "Уведомление о деятельности с уплатой единого налога",
            "МНС · Скачать XLS",
            Category,
            OriginalDocument: new Uri(MnsSite, "upload/iblock/35d/j73ujqlo7wbemgt1w6kd9j8mc8gbymd0/Уведомление об осуществлении деятельности с уплатой единого налога с индивидуальных предпринимателей и иных физических лиц.XLS"))
    });

    public static string? ValidateExtract(IReadOnlyDictionary<string, string> fields)
    {
        bool ReadDate(string part, out DateOnly date)
        {
            string day = fields.GetValueOrDefault($"день {part}", "").Trim().PadLeft(2, '0');
            string month = fields.GetValueOrDefault($"месяц {part}", "").Trim().PadLeft(2, '0');
            string year = fields.GetValueOrDefault($"год {part}", "").Trim();
            return DateOnly.TryParseExact($"{day}.{month}.{year}", "dd.MM.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        if (!ReadDate("начала", out var from) || !ReadDate("окончания", out var to))
            return "Проверьте день, месяц и год начала и окончания налогового периода.";
        if (from > to)
            return "Дата начала налогового периода должна быть не позже даты окончания.";
        if (!ReadDate("подписания", out _))
            return "Проверьте день, месяц и год подписания заявления.";
        if (fields.GetValueOrDefault("отметка для личного кабинета", "").Trim() is not ("" or "Х" or "X"))
            return "Для уведомления в личном кабинете укажите «Х» или оставьте поле пустым.";

        return null;
    }
}
