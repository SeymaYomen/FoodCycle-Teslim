using DevExpress.XtraEditors;
using FoodCycle.Business.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Common;

/// <summary><see cref="IUiDialogs"/>'ın DevExpress pencereleriyle uygulaması.</summary>
internal sealed class XtraDialogs : IUiDialogs
{
    public void ShowError(IWin32Window? owner, BusinessError error) =>
        XtraMessageBox.Show(owner, ErrorTexts.Message(error), ErrorTexts.Title(error.Code), MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public void ShowUnexpected(IWin32Window? owner, Exception exception)
    {
        DiagnosticLog.Write(exception);
        XtraMessageBox.Show(owner, ErrorTexts.UnexpectedMessage, ErrorTexts.UnexpectedTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public void ShowInfo(IWin32Window? owner, string title, string message) =>
        XtraMessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public void ShowWarning(IWin32Window? owner, string title, string message) =>
        XtraMessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public string? AskPdfPath(IWin32Window? owner, string title, string suggestedFileName)
    {
        using var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedFileName,
            Filter = "PDF belgesi (*.pdf)|*.pdf",
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    public bool Confirm(IWin32Window? owner, string title, string message) =>
        XtraMessageBox.Show(owner, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
        == DialogResult.Yes;

    public string? AskText(IWin32Window? owner, string title, string prompt, int maxLength)
    {
        using var form = new TextPromptForm(title, prompt, maxLength);
        return form.ShowDialog(owner) == DialogResult.OK ? form.TextEdit.Text : null;
    }

    public CloseFailedDeliveryInput? AskCloseFailedDelivery(IWin32Window? owner, bool awaitingConfirmation)
    {
        using var form = new CloseFailedDeliveryForm(awaitingConfirmation);
        return form.ShowDialog(owner) == DialogResult.OK ? form.ToInput() : null;
    }

    public bool ShowNewDonation(IWin32Window? owner, UiContext context)
    {
        using var form = new NewDonationForm(context);
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    public bool ShowNewNeedRequest(IWin32Window? owner, UiContext context)
    {
        using var form = new NewNeedRequestForm(context);
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    public bool ShowNewUser(IWin32Window? owner, UiContext context)
    {
        using var form = new NewUserForm(context);
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    public void ShowHistory(IWin32Window? owner, string title, IReadOnlyList<AuditRow> rows)
    {
        using var form = new HistoryForm(title, rows);
        form.ShowDialog(owner);
    }
}
