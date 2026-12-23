using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Tests.Modules;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Startup;

/// <summary>
/// Uygulamanın gerçek pencere akışı (<see cref="FoodCycleApplication.Run"/>, gerçek mesaj döngüleri): demo hesapları, hatalı ve doğru giriş, her
/// rolün bütün ekranları, satır seçimi, hızlı ekran değiştirme, yükleme sürerken çıkış ve yeniden giriş. Servis çağrısından sonraki arayüz kodu
/// arayüz iş parçacığında sürmelidir: pencere başka bir iş parçacığından kapatılırsa DevExpress metin kutuları odak kaybederken
/// NullReferenceException verir. Mesaj işlenirken oluşan yakalanmamış istisnalar <see cref="Sta"/> tarafından teste taşınır.
/// </summary>
[Trait("Katman", "UI")]
public sealed class ApplicationFlowUiTests
{
    [Fact]
    public void GercekAkis_DortRol_ButunEkranlar_ArayuzIsParcacigindaKalir_YakalanmamisHataOlusmaz() => Sta.Run(() =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var flow = new Flow(app, [Yonetici, Firin, Asevi, Gonullu]);
        using var starter = new System.Windows.Forms.Timer { Interval = 10 };
        starter.Tick += async (_, _) =>
        {
            starter.Stop();
            await flow.DriveAsync();
        };
        starter.Start();

        FoodCycleApplication.Run(app.Services);

        Assert.Null(flow.Failure);
        Assert.Equal(4, flow.CompletedSessions);
        Assert.Equal(20, flow.VisitedModules.Distinct().Count());
        Assert.True(flow.SelectedRows > 0);
        Assert.Empty(flow.WrongThreadEvents);
        return Task.CompletedTask;
    });

    [Fact]
    public void TestAltyapisi_MesajIslenirkenOlusanHatayi_TesteTasir_PencereAcipBeklemez()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Sta.Run(async () =>
        {
            using var form = Sta.ShowOffscreen(new XtraForm());
            form.BeginInvoke(() => throw new InvalidOperationException("mesaj döngüsü hatası"));
            await Task.Delay(50);
        }));

        Assert.Equal("mesaj döngüsü hatası", error.Message);
    }

    [Fact]
    public void TestAltyapisi_AwaitSonrasiArayuzIsParcacigindadir_YanlisIsParcacigindanKapatmaYakalanir() => Sta.Run(async () =>
    {
        var uiThread = Environment.CurrentManagedThreadId;
        using var app = Demo();
        using var login = Sta.ShowOffscreen(new LoginForm(app.Services));
        login.EmailEdit.Text = Yonetici;
        login.PasswordEdit.Text = "yanlış parola denemesi";
        await login.SubmitAsync();
        Assert.Equal(uiThread, Environment.CurrentManagedThreadId);

        login.PasswordEdit.Focus();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(login.Close));
        Assert.False(login.IsDisposed);
        Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
    });

    /// <summary>Açık pencereleri kullanıcı gibi sürer; denetim olaylarının hangi iş parçacığında oluştuğunu kaydeder.</summary>
    private sealed class Flow(UiTestApp app, string[] users)
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        private readonly HashSet<Control> _watched = [];

        public Exception? Failure { get; private set; }

        public int CompletedSessions { get; private set; }

        public int SelectedRows { get; private set; }

        public List<string> VisitedModules { get; } = [];

        public List<string> WrongThreadEvents { get; } = [];

        public async Task DriveAsync()
        {
            try
            {
                var credentials = await WaitForAsync<DemoCredentialsForm>();
                credentials.DialogResult = DialogResult.OK;
                credentials.Close();

                foreach (var user in users)
                {
                    await LoginAsync(await WaitForAsync<LoginForm>(), user);
                    var main = await WaitForAsync<MainForm>();
                    await VisitAsync(main, user);
                    CompletedSessions++;

                    // Son ekran yüklenirken çıkılır.
                    _ = main.ShowModuleAsync(main.MenuItems[0]);
                    main.Logout();
                }

                (await WaitForAsync<LoginForm>()).Close();
            }
            catch (Exception exception)
            {
                // Akış yarıda kalırsa açık pencereler kapatılır; aksi hâlde gerçek mesaj döngüsü testi süresiz bekletirdi.
                Failure = exception;
                while (OwnForms().FirstOrDefault() is { } open)
                {
                    open.Close();
                    await Task.Delay(20);
                }
            }
        }

        private async Task LoginAsync(LoginForm login, string user)
        {
            login.EmailEdit.Text = user;
            login.PasswordEdit.Focus();
            login.PasswordEdit.Text = "yanlış parola denemesi";
            login.LoginButton.PerformClick();
            await UntilAsync(() => login.ErrorLabel.Text.Length > 0, "hatalı giriş iletisi");

            login.ShowPasswordCheck.Checked = true;
            login.EmailEdit.Focus();
            login.PasswordEdit.Focus();
            login.ShowPasswordCheck.Checked = false;
            login.PasswordEdit.Text = app.PasswordOf(user);
            login.LoginButton.PerformClick();
        }

        private async Task VisitAsync(MainForm main, string user)
        {
            foreach (var item in main.MenuItems)
            {
                await main.ShowModuleAsync(item);
                Watch(main.ActiveModule!);
                VisitedModules.Add(user + "/" + item);
                foreach (var view in Descendants(main.ActiveModule!).OfType<GridControl>().Select(grid => grid.MainView).OfType<GridView>().ToList())
                {
                    for (var row = 0; row < view.RowCount; row++)
                    {
                        view.FocusedRowHandle = row;
                        SelectedRows++;
                        await Task.Delay(1);
                    }
                }

                // Odak bir metin kutusundayken (arama alanı, tarih süzgeci) ekran değiştirilir.
                Descendants(main.ActiveModule!).OfType<TextEdit>().FirstOrDefault(edit => edit.CanFocus)?.Focus();
            }

            // Yüklemeler bitmeden art arda ekran değiştirme.
            await Task.WhenAll(main.MenuItems.Select(item => main.ShowModuleAsync(item)).ToList());
        }

        private async Task<T> WaitForAsync<T>()
            where T : Form
        {
            T? found = null;
            await UntilAsync(() => (found = OwnForms().OfType<T>().FirstOrDefault(form => form.Visible)) is not null, typeof(T).Name);
            found!.Location = new Point(-3000, -3000);
            Watch(found);
            return found;
        }

        private async Task UntilAsync(Func<bool> condition, string what)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException($"Beklenen durum oluşmadı: {what}");
                }

                await Task.Delay(5);
            }
        }

        /// <summary>Testler yan yana çalışabilir; yalnızca bu iş parçacığının pencereleri sürülür.</summary>
        private static List<Form> OwnForms() =>
            Application.OpenForms.Cast<Form>().Where(form => form.IsHandleCreated && !form.IsDisposed && !form.InvokeRequired).ToList();

        private void Watch(Control root)
        {
            foreach (var control in Descendants(root).Prepend(root).Where(_watched.Add))
            {
                var name = $"{root.GetType().Name}/{control.GetType().Name}";
                control.TextChanged += (_, _) => Check(name + " metin");
                control.EnabledChanged += (_, _) => Check(name + " etkinlik");
                control.HandleDestroyed += (_, _) => Check(name + " kapanış");
            }
        }

        private void Check(string what)
        {
            if (Environment.CurrentManagedThreadId != _uiThread)
            {
                lock (WrongThreadEvents)
                {
                    WrongThreadEvents.Add(what);
                }
            }
        }

        private static IEnumerable<Control> Descendants(Control root) =>
            root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));
    }
}
