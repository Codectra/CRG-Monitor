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
        AllDifferent(Enum.GetValues<StripWidth>().Select(t.Name));
        foreach (bool side in (bool[])[false, true]) AllDifferent(Enum.GetValues<StripPlacement>().Select(placement => t.Name(placement, side)));
        AllDifferent([t.AsStrip, .. Enum.GetValues<StripStyle>().Select(t.Name)]);
        AllDifferent([t.AsStrip, .. Enum.GetValues<GraphStyle>().Select(t.Name)]);
        AllDifferent([t.AsStrip, .. Enum.GetValues<StripWidth>().Select(t.Name)]);
        AllDifferent([t.Number, t.Graph, t.NumberAndGraph]);
        AllDifferent([t.Show, t.Look, t.GraphType, t.Width, t.Content, t.MoveLeft, t.MoveRight, t.MoveUp, t.MoveDown, t.Rename, t.Remove, t.RedFrom]);
        AllDifferent([t.Temperatures, t.AddTemperature, t.Placement, t.Look, t.GraphType, t.Width, t.Colors, t.Refresh, t.Autostart, t.LanguageMenu, t.CheckForUpdates, t.CheckNow, t.UpdateTo, t.Support, t.Exit]);
        AllDifferent([t.UpToDate, t.UpdateFound, t.CheckFailed, t.UpdateFailed]);
        AllDifferent([t.ReportProblem, t.WhatFails, t.SendToGitHub, t.Copy, t.Close]);
        Assert.EndsWith("…", t.ReportProblem); // it opens a window
        Assert.All([t.SendToGitHub, t.SendNote], text => Assert.Contains("GitHub", text));
        Assert.EndsWith("…", t.SendToGitHub); // it does not send by itself yet
        Assert.Contains("+V", t.TooLongToSend);
        Assert.Contains("{0}", t.UpdateTo);
        Assert.Contains("{0}", t.UpdateFound);
        Assert.All([t.CheckNow, t.UpToDate, t.CheckFailed], text => Assert.DoesNotContain("{", text));
        Assert.DoesNotContain(t.AdminTemperatures, new[] { t.Temperatures, t.AddTemperature });
    }

    /// <summary>All texts are strings in a row, so a swapped line would compile.</summary>
    [Fact]
    public void Texts_are_in_their_places()
    {
        var t = MenuTexts.For(Language.English);
        Assert.Equal(["Show", "Content", "Number", "Numbers only", "Same as the strip"], new[] { t.Show, t.Content, t.Number, t.LookColumns, t.AsStrip });
        Assert.Equal(["Look", "Graph type", "Width", "Colors", "Refresh interval", "Check for updates", "Support CRG Monitor", "Exit", "Report a problem…"], new[] { t.Look, t.GraphType, t.Width, t.Colors, t.Refresh, t.CheckForUpdates, t.Support, t.Exit, t.ReportProblem });
        t = MenuTexts.For(Language.Slovak);
        Assert.Equal(["Vzhľad", "Typ grafu", "Šírka", "Farby", "Obnovovanie", "Kontrolovať aktualizácie", "Podporiť CRG Monitor", "Ukončiť", "Nahlásiť problém…"], new[] { t.Look, t.GraphType, t.Width, t.Colors, t.Refresh, t.CheckForUpdates, t.Support, t.Exit, t.ReportProblem });
        Assert.All(Enum.GetValues<Language>(), language => Assert.Equal(StripWidthWords[language], MenuTexts.For(language).Name(StripWidth.Narrow)));
        t = MenuTexts.For(Language.English);
        string[] Places(bool side) => Enum.GetValues<StripPlacement>().Select(placement => t.Name(placement, side)).ToArray();
        Assert.Equal(["Move up", "Move down", "Placement"], new[] { t.MoveUp, t.MoveDown, t.Placement });
        Assert.Equal(["On the taskbar, left", "On the taskbar, center", "On the taskbar, right", "Floating, horizontal", "Floating, vertical"], Places(side: false));
        Assert.Equal(["On the taskbar, top", "On the taskbar, center", "On the taskbar, bottom", "Floating, horizontal", "Floating, vertical"], Places(side: true));
        t = MenuTexts.For(Language.Slovak);
        Assert.Equal(["Posunúť nahor", "Posunúť nadol", "Umiestnenie"], new[] { t.MoveUp, t.MoveDown, t.Placement });
        Assert.Equal(["Skontrolovať aktualizácie teraz", "Máte najnovšiu verziu.", "K dispozícii je verzia {0}. Chcete aktualizovať teraz?", "Aktualizácie sa nepodarilo skontrolovať. Skúste to neskôr."], new[] { t.CheckNow, t.UpToDate, t.UpdateFound, t.CheckFailed });
        Assert.Equal(["Na paneli úloh vľavo", "Na paneli úloh v strede", "Na paneli úloh vpravo", "Voľne vodorovne", "Voľne zvislo"], Places(side: false));
        Assert.Equal(["Na paneli úloh hore", "Na paneli úloh v strede", "Na paneli úloh dole", "Voľne vodorovne", "Voľne zvislo"], Places(side: true));
    }

    private static readonly Dictionary<Language, string> StripWidthWords = new()
    {
        [Language.English] = "Narrow", [Language.Slovak] = "Úzka", [Language.Czech] = "Úzká", [Language.Polish] = "Wąska", [Language.Hungarian] = "Keskeny",
        [Language.German] = "Schmal", [Language.Ukrainian] = "Вузька", [Language.Spanish] = "Estrecha", [Language.French] = "Étroite", [Language.Italian] = "Stretta",
        [Language.Portuguese] = "Estreita", [Language.Russian] = "Узкая", [Language.Chinese] = "窄", [Language.Japanese] = "狭い",
    };

    /// <summary>The name says whom the support goes to, also to someone who does not read the language.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Support_names_the_program(Language language) =>
        Assert.Contains("CRG Monitor", MenuTexts.For(language).Support);

    /// <summary>What a portable copy has to say at its start.</summary>
    [Fact]
    public void Problems_of_a_portable_copy_are_explained_in_every_language()
    {
        foreach (var language in Enum.GetValues<Language>())
        {
            var texts = MenuTexts.For(language);
            Assert.Contains("CRG Monitor", texts.AlreadyRunning);
            Assert.Contains("{0}", texts.AlreadyRunning); // the name of the last item of the menu
            Assert.Contains("CRG Monitor", texts.CannotSave);
            Assert.Contains("PawnIO", texts.DriverNeeded);
            Assert.Contains("PawnIO", texts.DriverFailed);
        }
        AllDifferent(Enum.GetValues<Language>().Select(language => MenuTexts.For(language).AdminTemperatures));
        Assert.All(Enum.GetValues<Language>(), language => Assert.InRange(MenuTexts.For(language).AdminTemperatures.Length, 1, 32)); // the longest item makes the whole menu wide
        AllDifferent(Enum.GetValues<Language>().Select(language => MenuTexts.For(language).DriverNeeded));
        AllDifferent(Enum.GetValues<Language>().Select(language => MenuTexts.For(language).DriverFailed));
        AllDifferent(Enum.GetValues<Language>().Select(language => MenuTexts.For(language).AlreadyRunning));
        AllDifferent(Enum.GetValues<Language>().Select(language => MenuTexts.For(language).CannotSave));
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
            Assert.NotEqual(english.Width, texts.Width);
            Assert.NotEqual(english.MoveUp, texts.MoveUp);
            Assert.NotEqual(english.MoveDown, texts.MoveDown);
            foreach (var placement in Enum.GetValues<StripPlacement>())
                foreach (bool side in (bool[])[false, true]) Assert.NotEqual(english.Name(placement, side), texts.Name(placement, side));
            Assert.NotEqual(english.CheckForUpdates, texts.CheckForUpdates);
            Assert.NotEqual(english.UpdateTo, texts.UpdateTo);
            Assert.NotEqual(english.UpdateFailed, texts.UpdateFailed);
            Assert.NotEqual(english.CheckNow, texts.CheckNow);
            Assert.NotEqual(english.UpToDate, texts.UpToDate);
            Assert.NotEqual(english.UpdateFound, texts.UpdateFound);
            Assert.NotEqual(english.CheckFailed, texts.CheckFailed);
            Assert.NotEqual(english.Support, texts.Support);
            Assert.NotEqual(english.CopyFailed, texts.CopyFailed);
        }
    }

    private static void AllDifferent(IEnumerable<string> names) => Assert.Equal(names.Count(), names.Distinct().Count());
}
