public class MenuTextsTests
{
    public static TheoryData<Language> Languages => new(Enum.GetValues<Language>());

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_text_is_filled_in(Language language)
    {
        var texts = MenuTexts.For(language);
        foreach (var property in typeof(MenuTexts).GetProperties().Where(p => p.PropertyType == typeof(string)))
        {
            var text = (string)property.GetValue(texts)!;
            Assert.False(string.IsNullOrWhiteSpace(text), property.Name);
            Assert.Equal(text.Trim(), text);
            Assert.DoesNotContain('&', text); // Windows menus turn it into an underline
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Choices_in_one_menu_have_different_names(Language language)
    {
        var t = MenuTexts.For(language);
        AllDifferent(Enum.GetValues<StripStyle>().Select(t.Name));
        AllDifferent(Enum.GetValues<GraphStyle>().Select(t.Name));
        AllDifferent(Enum.GetValues<ColorTheme>().Select(t.Name));
        AllDifferent([t.Show, t.Number, t.Graph, t.NumberAndGraph, t.MoveLeft, t.MoveRight, t.Rename, t.Remove, t.RedFrom]);
        AllDifferent([t.Temperatures, t.AddTemperature, t.Look, t.GraphType, t.Colors, t.Refresh, t.Autostart, t.LanguageMenu, t.CheckForUpdates, t.UpdateTo, t.Exit]);
        Assert.Contains("{0}", t.UpdateTo);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_language_menu_can_be_found_from_any_language(Language language) =>
        Assert.Contains("Language", MenuTexts.For(language).LanguageMenu);

    [Fact]
    public void Languages_are_listed_under_their_own_names()
    {
        var names = Enum.GetValues<Language>().Select(MenuTexts.OwnName).ToArray();
        AllDifferent(names);
        Assert.Equal(["English", "Slovenčina", "Čeština", "Polski", "Magyar", "Deutsch", "Українська"], names.Take(7));
    }

    [Fact]
    public void Translations_are_not_copies_of_english()
    {
        var english = MenuTexts.For(Language.English);
        foreach (var language in Enum.GetValues<Language>().Where(l => l != Language.English))
        {
            var texts = MenuTexts.For(language);
            Assert.NotEqual(english.Exit, texts.Exit);
            Assert.NotEqual(english.Temperatures, texts.Temperatures);
            Assert.NotEqual(english.Autostart, texts.Autostart);
            Assert.NotEqual(english.CheckForUpdates, texts.CheckForUpdates);
            Assert.NotEqual(english.UpdateTo, texts.UpdateTo);
            Assert.NotEqual(english.UpdateFailed, texts.UpdateFailed);
        }
    }

    private static void AllDifferent(IEnumerable<string> names) => Assert.Equal(names.Count(), names.Distinct().Count());
}
