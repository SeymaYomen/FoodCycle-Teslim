using System.ComponentModel;
using System.Runtime.InteropServices;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.Business.Demo;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// P-17 / DD-46: demo veri tabanı ilk kez kurulduğunda rastgele üretilen demo parolalarını bir kez gösterir. Parolalar kaynak kodda ve veri
/// tabanında yoktur (yalnızca özetleri saklanır); pencere kapandıktan sonra bellekten bırakılır. Seçili hesabın parolası "Parolayı kopyala"
/// düğmesiyle veya Ctrl+C ile panoya yalnızca parola olarak kopyalanır; satırın diğer sütunları ve sütun başlıkları kopyalanmaz.
/// </summary>
internal sealed class DemoCredentialsForm : FoodCycleForm
{
    private readonly GridView _view;
    private readonly Action<string> _setClipboard;

    /// <summary>Penceredeki uyarı metni (testler için).</summary>
    internal string NoteText { get; }

    public DemoCredentialsForm(IReadOnlyList<DemoCredential> credentials, string? credentialsFile = null)
        : this(credentials, Clipboard.SetText, credentialsFile)
    {
    }

    /// <summary>Pano yazıcısı testlerde değiştirilir; böylece testler gerçek panoya dokunmaz.</summary>
    internal DemoCredentialsForm(IReadOnlyList<DemoCredential> credentials, Action<string> setClipboard, string? credentialsFile = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        _setClipboard = setClipboard ?? throw new ArgumentNullException(nameof(setClipboard));
        Text = "FoodCycle — Demo hesapları";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(760, 470);
        MinimizeBox = false;

        var (grid, view) = Ui.ReadOnlyGrid();
        _view = view;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsFind.AlwaysVisible = false;
        view.OptionsView.ShowFooter = false;
        view.OptionsClipboard.CopyColumnHeaders = DefaultBoolean.False;
        view.KeyDown += (_, e) =>
        {
            if (TryHandleCopyKey(e.KeyData))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        Rows = credentials.Select(c => new CredentialRow { Email = c.Email, Role = DisplayNames.Of(c.Role), Password = c.Password }).ToList();
        grid.DataSource = Rows;
        Ui.FormatColumns(view);

        // Sütunlar içeriğe göre ölçüldükten sonra tablo genişliğine yayılır; sağda boş alan kalmaz, metin kesilmez.
        grid.Load += (_, _) => view.OptionsView.ColumnAutoWidth = true;

        NoteText = credentialsFile is null
            ? "Demo veri tabanı oluşturuldu. Aşağıdaki parolalar rastgele üretildi ve YALNIZCA ŞİMDİ gösteriliyor; veri tabanında yalnızca "
                + "özetleri saklanır ve tekrar gösterilemez. Bir satır seçip \"Parolayı kopyala\" düğmesiyle (veya Ctrl+C ile) parolayı panoya "
                + "alabilir, giriş penceresinde Ctrl+V ile yapıştırabilirsiniz. Parolalar kaybolursa demo veri tabanı dosyası silinip uygulama "
                + "yeniden açılmalıdır. Bu hesaplar yalnızca demo veri tabanındadır."
            : "Demo veri tabanı oluşturuldu. Aşağıdaki parolalar rastgele üretildi; veri tabanında yalnızca özetleri saklanır. İsteğiniz üzerine "
                + "parolalar ayrıca şu metin dosyasına yazıldı; dosyayı yalnızca sizin Windows hesabınız okuyabilir, paylaşmayın ve demodan sonra "
                + "silin (demo-baslat.ps1 -ParolaDosyalariniSil): " + credentialsFile
                + ". Bir satır seçip \"Parolayı kopyala\" düğmesiyle (veya Ctrl+C ile) parolayı panoya alabilir, giriş penceresinde Ctrl+V ile "
                + "yapıştırabilirsiniz. Bu hesaplar yalnızca demo veri tabanındadır.";
        var note = Ui.Note(NoteText, CalloutKind.Warning);
        CopyButton = Ui.Button("Parolayı kopyala", icon: Icons.Copy);
        CopyButton.Click += (_, _) => CopySelectedPassword();
        CopyStatus = new LabelControl { AutoSizeMode = LabelAutoSizeMode.None, Dock = DockStyle.Fill };
        CopyStatus.Appearance.ForeColor = Theme.BrandDark;
        CopyStatus.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        var close = Ui.Button("Not aldım, devam et", icon: Icons.Check, primary: true);
        close.DialogResult = DialogResult.OK;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(close);
        buttons.Controls.Add(CopyButton);
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(16, 12, 12, 12) };
        footer.Controls.Add(CopyStatus);
        footer.Controls.Add(buttons);
        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(16) };
        body.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        body.Controls.Add(grid);
        body.Controls.Add(note);
        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(new BrandBanner("Demo hesapları", "Parolalar yalnızca bu pencerede, bir kez gösterilir"));
        AcceptButton = close;
    }

    internal IReadOnlyList<CredentialRow> Rows { get; }

    internal SimpleButton CopyButton { get; }

    /// <summary>Kopyalama sonucunu bildirir; parolanın kendisini içermez.</summary>
    internal LabelControl CopyStatus { get; }

    /// <summary>Seçili satır (tablonun sıralamasına göre); seçim yoksa <c>null</c>.</summary>
    internal CredentialRow? SelectedRow => _view.GetFocusedRow() as CredentialRow;

    internal void SelectRow(string email)
    {
        var index = Rows.ToList().FindIndex(r => string.Equals(r.Email, email, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _view.FocusedRowHandle = _view.GetRowHandle(index);
        }
    }

    /// <summary>Seçili hesabın yalnızca parolasını panoya yazar. Kopyalanan e-posta adresini döndürür; kopyalanamazsa <c>null</c>.</summary>
    internal string? CopySelectedPassword()
    {
        var row = SelectedRow;
        if (row is null)
        {
            CopyStatus.Text = "Önce listeden bir hesap seçin.";
            return null;
        }

        try
        {
            _setClipboard(row.Password);
        }
        catch (ExternalException)
        {
            CopyStatus.Text = "Pano şu anda kullanılamıyor; birkaç saniye sonra yeniden deneyin.";
            return null;
        }

        CopyStatus.Text = $"{row.Email} hesabının parolası panoya kopyalandı.";
        return row.Email;
    }

    /// <summary>Ctrl+C ile tablonun varsayılan satır kopyalaması yerine yalnızca seçili parolayı kopyalar.</summary>
    internal bool TryHandleCopyKey(Keys keyData)
    {
        if (keyData is not (Keys.Control | Keys.C) and not (Keys.Control | Keys.Insert))
        {
            return false;
        }

        CopySelectedPassword();
        return true;
    }

    internal sealed class CredentialRow
    {
        [DisplayName("E-posta")] public string Email { get; init; } = "";
        [DisplayName("Rol")] public string Role { get; init; } = "";
        [DisplayName("Parola")] public string Password { get; init; } = "";
    }
}
