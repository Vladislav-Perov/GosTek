using GosTek.Models;
using GosTek.Services;
using Xunit;

namespace GosTek.Tests;

public class AutoFillAndSmartInputTests
{
    private static readonly ProfileData SampleProfile = new(
        FullName: "Иванов Иван Иванович",
        OrgName: "ИП Иванов И.И.",
        Unp: "191234567",
        Address: "г. Минск, ул. Независимости, 10",
        Phone: "+375 29 123-45-67",
        Passport: "MP1234567",
        Account: "BY00UNBS00000000000000000000");

    [Theory]
    [InlineData("ФИО руководителя")]
    [InlineData("УНП заказчика")]
    [InlineData("Адрес контрагента")]
    [InlineData("Счёт получателя")]
    [InlineData("Телефон директора")]
    [InlineData("Декан ФИО")]
    [InlineData("Зав. кафедрой ФИО")]
    [InlineData("Секретарь ФИО")]
    [InlineData("Кому")]
    [InlineData("RectorName")]
    [InlineData("DeanName")]
    public void ResolveFromProfile_ForeignPartyFields_AreNotFilledWithUserProfile(string label)
    {
        Assert.True(TemplateEngine.IsForeignPartyField(label));
        Assert.Equal(ProfileSource.None, TemplateEngine.GuessSource(label));
        Assert.Null(TemplateEngine.ResolveFromProfile(label, SampleProfile));
    }

    [Theory]
    [InlineData("ФИО заявителя", "Иванов Иван Иванович")]
    [InlineData("Ваш УНП", "191234567")]
    [InlineData("От кого (ФИО)", "Иванов Иван Иванович")]
    [InlineData("И.О. Фамилия", "Иванов И. И.")]
    public void ResolveFromProfile_SelfPartyFields_FillNormally(string label, string expected)
    {
        Assert.False(TemplateEngine.IsForeignPartyField(label));
        Assert.Equal(expected, TemplateEngine.ResolveFromProfile(label, SampleProfile));
    }

    [Fact]
    public void GuessSource_CoversAllStandardProfileFields()
    {
        Assert.Equal(ProfileSource.OrgName, TemplateEngine.GuessSource("Организация"));
        Assert.Equal(ProfileSource.Unp, TemplateEngine.GuessSource("УНП"));
        Assert.Equal(ProfileSource.Phone, TemplateEngine.GuessSource("Телефон"));
        Assert.Equal(ProfileSource.Account, TemplateEngine.GuessSource("Расчётный счёт"));
    }

    [Theory]
    [InlineData("Имя файла", false)]
    [InlineData("Имя документа", false)]
    [InlineData("Имя шаблона", false)]
    [InlineData("Имя пользователя", false)]
    [InlineData("Имя студента", true)]
    [InlineData("Имя заявителя", true)]
    [InlineData("Отчество", true)]
    [InlineData("Фамилия", true)]
    public void IsFioField_ExcludesTechnicalNames_KeepsPersonNames(string label, bool expected)
    {
        Assert.Equal(expected, SmartInputHelper.IsFioField(label));
    }
}
