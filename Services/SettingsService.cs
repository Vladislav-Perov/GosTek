/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Фасад управления настройками приложения (папки, темы, конфликты) на базе Preferences
 * СОДЕРЖИМОЕ: SettingsService, NameMode, ConflictMode, AfterSaveAction
 * ЗАВИСИМОСТИ: Microsoft.Maui.Storage.Preferences
 * ==============================================================================
 */
namespace GosTek;

/// <summary>Как называть файл по умолчанию.</summary>
public enum NameMode { Template, TemplateDate }

/// <summary>Что делать, если файл с таким именем уже есть.</summary>
public enum ConflictMode { Number, Overwrite, Ask }

/// <summary>Что делать после сохранения файла.</summary>
public enum AfterSaveAction { Ask, Open, Share, Nothing }

/// <summary>
/// Настройки приложения. Хранятся в Preferences: здесь нет секретов
/// (профиль лежит отдельно, в SecureStorage). Любое изменение вызывает Changed.
/// </summary>
public static class SettingsService
{
    private const string KeyFolder = "set_save_folder";
    private const string KeyTemplates = "set_templates_folder";
    private const string KeyPreviewFit = "set_preview_fit_page";
    private const string KeyPreferPdf = "set_prefer_pdf";
    private const string KeyFieldHelp = "set_field_help";
    private const string KeyName = "set_name_mode";
    private const string KeyConflict = "set_conflict_mode";
    private const string KeyAfterSave = "set_after_save";
    private const string KeyTextGenerationConsent = "set_text_generation_consent_accepted";
    private const string KeyAiMaskSilent = "set_ai_mask_ambiguous_silent";
    private const string KeyMascotAnimation = "set_mascot_animation";

    /// <summary>Изменилась любая настройка. На событие подписана панель настроек.</summary>
    public static event Action? Changed;

    /// <summary>Папка по умолчанию на ПК: Документы\GosTek.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "GosTek");

    /// <summary>Папка сохранения на ПК. На Android не используется: там всегда Документы/GosTek.</summary>
    public static string SaveFolder
    {
        get {
            var path = Preferences.Default.Get(KeyFolder, "");
            return string.IsNullOrWhiteSpace(path) ? DefaultFolder : path;
        }
        set {
            if (string.IsNullOrWhiteSpace(value) || value == DefaultFolder)
                Preferences.Default.Remove(KeyFolder);
            else
                Preferences.Default.Set(KeyFolder, value);

            try { Directory.CreateDirectory(TemplatesFolder); } catch { }
            NotifyChanged();
        }
    }

    /// <summary>Папка шаблонов по умолчанию: Документы\\GosTek\\Шаблоны (на Android: данные приложения).</summary>
    public static string DefaultTemplatesFolder =>
#if ANDROID
        Path.Combine(FileSystem.AppDataDirectory, "Templates");
#else
        Path.Combine(DefaultFolder, "Шаблоны");
#endif

    /// <summary>Папка, из которой берутся шаблоны .docx.</summary>
    public static string TemplatesFolder
    {
        get {
            var path = Preferences.Default.Get(KeyTemplates, "");
            return string.IsNullOrWhiteSpace(path) ? DefaultTemplatesFolder : path;
        }
        set {
            if (string.IsNullOrWhiteSpace(value) || value == DefaultTemplatesFolder)
                Preferences.Default.Remove(KeyTemplates);
            else
                Preferences.Default.Set(KeyTemplates, value);

            try { Directory.CreateDirectory(TemplatesFolder); } catch { }
            NotifyChanged();
        }
    }

    public static bool IsDefaultTemplatesFolder => string.IsNullOrWhiteSpace(Preferences.Default.Get(KeyTemplates, ""));

    public static bool IsDefaultFolder => string.IsNullOrWhiteSpace(Preferences.Default.Get(KeyFolder, ""));

    public static bool FitPreviewPage
    {
        get => Preferences.Default.Get(KeyPreviewFit, true);
        set => WriteFlag(KeyPreviewFit, value);
    }

    public static bool PreferPdf
    {
        get => Preferences.Default.Get(KeyPreferPdf, true);
        set => WriteFlag(KeyPreferPdf, value);
    }

    public static bool ShowFieldHelp
    {
        get => Preferences.Default.Get(KeyFieldHelp, true);
        set => WriteFlag(KeyFieldHelp, value);
    }

    /// <summary>Показывать плавную анимацию персонажа «Гостик».</summary>
    public static bool MascotAnimationEnabled
    {
        get
        {
            bool enabled = true;
            try { enabled = Preferences.Default.Get(KeyMascotAnimation, true); }
            catch { }
            Helpers.AnimationHelper.ReduceMotionEnabled = !enabled;
            return enabled;
        }
        set
        {
            Helpers.AnimationHelper.ReduceMotionEnabled = !value;
            try { Preferences.Default.Set(KeyMascotAnimation, value); }
            catch { }
            NotifyChanged();
        }
    }

    internal static void SyncAnimationPreference()
    {
        _ = MascotAnimationEnabled;
    }

    private static void WriteFlag(string key, bool value)
    {
        if (Preferences.Default.Get(key, true) == value)
            return;

        Preferences.Default.Set(key, value);
    }

    public static NameMode Name
    {
        get => ReadEnum(KeyName, NameMode.Template);
        set => WriteEnum(KeyName, value);
    }

    public static ConflictMode Conflict
    {
        get => ReadEnum(KeyConflict, ConflictMode.Number);
        set => WriteEnum(KeyConflict, value);
    }

    public static AfterSaveAction AfterSave
    {
        get => ReadEnum(KeyAfterSave, AfterSaveAction.Ask);
        set => WriteEnum(KeyAfterSave, value);
    }

    /// <summary>
    /// Согласие пользователя на обработку обезличенных запросов облачным сервисом ИИ.
    /// </summary>
    public static bool TextGenerationConsentAccepted
    {
        get => Preferences.Default.Get(KeyTextGenerationConsent, false);
        set
        {
            Preferences.Default.Set(KeyTextGenerationConsent, value);
            NotifyChanged();
        }
    }

    /// <summary>
    /// Действие при обнаружении неоднозначных потенциальных ПДн средней уверенности:
    /// True (по умолчанию) = автоматически мягко маскировать безопасным плейсхолдером;
    /// False = помечать как подозрительные и требовать явного подтверждения пользователя.
    /// </summary>
    public static bool AiMaskAmbiguousSilent
    {
        get
        {
            try { return Preferences.Default.Get(KeyAiMaskSilent, Services.PrivacyMasker.MaskAmbiguousSilent); }
            catch { return Services.PrivacyMasker.MaskAmbiguousSilent; }
        }
        set
        {
            Services.PrivacyMasker.MaskAmbiguousSilent = value;
            try { Preferences.Default.Set(KeyAiMaskSilent, value); }
            catch { }
            NotifyChanged();
        }
    }

    // Если в Preferences лежит число вне диапазона (например, после обновления), берём значение по умолчанию
    private static T ReadEnum<T>(string key, T fallback) where T : struct, Enum
    {
        var raw = Preferences.Default.Get(key, Convert.ToInt32(fallback));
        return Enum.IsDefined(typeof(T), raw) ? (T)Enum.ToObject(typeof(T), raw) : fallback;
    }

    private static void WriteEnum<T>(string key, T value) where T : struct, Enum
    {
        Preferences.Default.Set(key, Convert.ToInt32(value));
        NotifyChanged();
    }

    private static void NotifyChanged()
    {
        var handler = Changed;
        if (handler == null) return;
        foreach (var d in handler.GetInvocationList())
        {
            try
            {
                ((Action)d)();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService.Changed] Handler error: {ex.Message}");
            }
        }
    }
}
