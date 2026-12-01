using Iplik.Core.Text;

namespace Iplik.Tests;

public class TurkishTextTests
{
    [Theory]
    [ClassData(typeof(CultureTheoryData))]
    public void Fold_is_culture_independent(string culture)
    {
        TestSupport.InCulture(culture, () =>
        {
            Assert.Equal("istanbul", TurkishText.Fold("İSTANBUL"));
            Assert.Equal("igdir", TurkishText.Fold("IĞDIR"));
            Assert.Equal("igdir", TurkishText.Fold("ığdır"));
            Assert.Equal("sut ve cay", TurkishText.Fold("Süt ve Çay"));
            Assert.Equal("scguoi", TurkishText.Fold("ŞÇĞÜÖİ"));
            Assert.Equal("scguoi", TurkishText.Fold("şçğüöı"));
            Assert.Equal("hala", TurkishText.Fold("Hâlâ"));
        });
    }

    [Theory]
    [ClassData(typeof(CultureTheoryData))]
    public void FoldCase_keeps_diacritics_but_unifies_i_family(string culture)
    {
        TestSupport.InCulture(culture, () =>
        {
            Assert.Equal("şçğüöi", TurkishText.FoldCase("ŞÇĞÜÖI"));
            Assert.Equal("şçğüöi", TurkishText.FoldCase("şçğüöı"));
            Assert.Equal("ismail", TurkishText.FoldCase("İsmail"));
            Assert.Equal("ismail", TurkishText.FoldCase("ISMAIL"));
            Assert.Equal("ismail", TurkishText.FoldCase("ıSMAİL"));
            Assert.NotEqual(TurkishText.FoldCase("Çay"), TurkishText.FoldCase("Cay"));
            Assert.True(TurkishText.EqualsCase("AYŞE", "ayşe"));
        });
    }

    [Fact]
    public void Decomposed_and_precomposed_forms_fold_identically()
    {
        string precomposed = "Çay şeker İğne";
        string decomposed = precomposed.Normalize(System.Text.NormalizationForm.FormD);
        Assert.NotEqual(precomposed, decomposed);
        Assert.Equal(TurkishText.Fold(precomposed), TurkishText.Fold(decomposed));
        Assert.Equal(TurkishText.FoldCase(precomposed), TurkishText.FoldCase(decomposed));
    }

    [Fact]
    public void FoldWithMap_maps_back_to_original_ranges()
    {
        string text = "Bugün Çay içtik";
        var folded = TurkishText.FoldWithMap(text, stripDiacritics: true);
        Assert.Equal("bugun cay ictik", folded.Text);
        int idx = folded.Text.IndexOf("cay", StringComparison.Ordinal);
        var (start, length) = folded.ToOriginal(idx, 3);
        Assert.Equal("Çay", text.Substring(start, length));
    }

    [Fact]
    public void Empty_and_null_are_safe()
    {
        Assert.Equal(string.Empty, TurkishText.Fold(null));
        Assert.Equal(string.Empty, TurkishText.FoldCase(""));
        Assert.True(TurkishText.ContainsFolded("abc", ""));
    }

    [Fact]
    public void Long_strings_do_not_use_stack_buffer_unsafely()
    {
        string s = new string('İ', 5000);
        Assert.Equal(new string('i', 5000), TurkishText.Fold(s));
        Assert.Equal(new string('i', 5000), TurkishText.FoldCase(s));
    }
}
