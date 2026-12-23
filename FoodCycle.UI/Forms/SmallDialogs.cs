using DevExpress.XtraEditors;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Forms;

/// <summary>Zorunlu bir açıklama isteyen pencere (iptal gerekçesi, sorun açıklaması).</summary>
internal sealed class TextPromptForm : FoodCycleForm
{
    public TextPromptForm(string title, string prompt, int maxLength)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(500, 360);

        TextEdit = new MemoEdit();
        TextEdit.Properties.MaxLength = maxLength;
        var ok = Ui.Button("Tamam", icon: Icons.Check);
        ok.DialogResult = DialogResult.OK;
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;

        var layout = new FormLayout();
        layout.Field(prompt, TextEdit);
        layout.Full(Ui.Note($"En çok {maxLength} karakter. Metin denetim kaydına yazılır; kişisel veri girmeyin."));
        layout.Buttons(ok, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner(title, "Açıklama zorunludur", 60));
        CancelButton = cancel;
    }

    internal MemoEdit TextEdit { get; }
}

/// <summary>
/// UC-18 / P-6: başarısız teslimatın kapatılması. Gerekçe her zaman; onay bekleyen teslimde ayrıca kurumun teslim almadığını bildirdiğine
/// ilişkin açık beyan ve bilginin kaynağı istenir. Beyanın gerçekliği yazılım tarafından doğrulanmaz.
/// </summary>
internal sealed class CloseFailedDeliveryForm : FoodCycleForm
{
    public CloseFailedDeliveryForm(bool awaitingConfirmation)
    {
        Text = "Başarısız teslimi kapat";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(540, awaitingConfirmation ? 540 : 420);

        ReasonEdit = new MemoEdit();
        ReasonEdit.Properties.MaxLength = 200;
        NotReceivedEdit = new CheckEdit { Text = "Alıcı kurum gıdayı teslim almadığını bildirdi" };
        SourceEdit = new TextEdit();
        SourceEdit.Properties.MaxLength = 100;
        var ok = Ui.Button("Kapat", icon: Icons.Check);
        ok.DialogResult = DialogResult.OK;
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;

        var layout = new FormLayout();
        layout.Full(Ui.Note(
            "Tahsis \"Teslim başarısız\" olarak kapanır. Miktar stoğa dönmez ve talep karşılanmış sayılmaz; talebin açık kapasitesi yeniden açılır. "
            + "Bu işlem geri alınamaz.",
            CalloutKind.Warning));
        layout.Field("Gerekçe", ReasonEdit);
        if (awaitingConfirmation)
        {
            layout.Full(NotReceivedEdit);
            layout.Field("Bilginin kaynağı (ör. kurum yetkilisi ile telefon görüşmesi)", SourceEdit);
        }

        layout.Buttons(ok, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner("Başarısız teslimi kapat", "Yönetici işlemi · geri alınamaz", 60));
        CancelButton = cancel;
    }

    internal MemoEdit ReasonEdit { get; }

    internal CheckEdit NotReceivedEdit { get; }

    internal TextEdit SourceEdit { get; }

    internal CloseFailedDeliveryInput ToInput() =>
        new(ReasonEdit.Text, NotReceivedEdit.Checked, string.IsNullOrWhiteSpace(SourceEdit.Text) ? null : SourceEdit.Text);
}

/// <summary>Bir kaydın işlem geçmişi (salt okunur).</summary>
internal sealed class HistoryForm : FoodCycleForm
{
    public HistoryForm(string title, IReadOnlyList<AuditRow> rows)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(900, 420);
        MinimizeBox = false;
        var (grid, view) = Ui.ReadOnlyGrid("Bu kayıt için işlem geçmişi yok.");
        View = view;
        grid.DataSource = rows;
        Ui.FormatColumns(view);
        var panel = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(16) };
        panel.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        panel.Controls.Add(grid);
        Controls.Add(panel);
        Controls.Add(new BrandBanner(title, "Salt okunur · denetim kayıtları değiştirilemez", 60));
    }

    internal DevExpress.XtraGrid.Views.Grid.GridView View { get; }
}
