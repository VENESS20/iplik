using ICSharpCode.AvalonEdit;
using Iplik.App.Views;

namespace Iplik.App.Tests;

/// <summary>
/// Gerçek <see cref="MainWindow"/> ile (ekran dışında) davranış testleri. WPF Application nesnesi süreç başına bir kez
/// oluşturulabildiği için hepsi tek testte, tek STA iş parçacığında çalışır.
/// </summary>
public class MainWindowTests
{
    [Fact]
    public async Task Window_edits_reach_the_note_and_closing_never_empties_it()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        var results = Sta.Run(() =>
        {
            var app = new App();
            app.InitializeComponent();

            var window = new MainWindow(vm, app) { Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            window.Show();
            vm.OpenNote("Projeler/OyunPort/Toplantı Notları.md");
            var editor = (TextEditor)window.FindName("Editor");
            string shown = editor.Document.Text;

            editor.Document.Insert(0, "EK ");
            bool dirtyAfterTyping = vm.ActiveTab!.IsDirty;

            // İkinci sekmeye geçip geri dönmek metni değiştirmemeli.
            vm.OpenNote("Kavramlar/Çay.md");
            vm.OpenNote("Projeler/OyunPort/Toplantı Notları.md");
            string afterSwitch = editor.Document.Text;

            // Uygulamanın yaptığı gibi: pencere kapanır, ardından her şey kaydedilir.
            window.Close();
            vm.SaveAll();
            string tabText = vm.Tabs.First(t => t.Path.EndsWith("Toplantı Notları.md", StringComparison.Ordinal)).Text;
            string cayText = vm.Tabs.First(t => t.Path == "Kavramlar/Çay.md").Text;

            // Pencere yeniden açılınca aynı sekmeler gelir.
            var reopened = new MainWindow(vm, app) { Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            reopened.Show();
            string reopenedText = ((TextEditor)reopened.FindName("Editor")).Document.Text;
            reopened.Close();
            vm.SaveAll();
            session.Dispose();
            return (shown, dirtyAfterTyping, afterSwitch, tabText, cayText, reopenedText);
        });

        string original = "# Toplantı Notları\n";
        Assert.StartsWith(original, results.shown, StringComparison.Ordinal);
        Assert.True(results.dirtyAfterTyping);
        Assert.StartsWith("EK " + original, results.afterSwitch, StringComparison.Ordinal);
        Assert.StartsWith("EK " + original, results.tabText, StringComparison.Ordinal);
        Assert.StartsWith("# Çay", results.cayText, StringComparison.Ordinal);
        Assert.StartsWith("EK " + original, results.reopenedText, StringComparison.Ordinal);

        // Diskte: düzenleme kaydedildi, hiçbir not boşalmadı.
        Assert.StartsWith("EK " + original, f.Read("Projeler/OyunPort/Toplantı Notları.md"), StringComparison.Ordinal);
        Assert.Equal("# Çay\n\nSıcak içilir. Bkz. [[Kahve]]\n", f.Read("Kavramlar/Çay.md"));
        Assert.DoesNotContain(Directory.EnumerateFiles(f.Vault, "*.md", SearchOption.AllDirectories),
            p => new FileInfo(p).Length == 0 && !p.EndsWith("Boş.md", StringComparison.Ordinal));
    }
}
