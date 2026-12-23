using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Entities.Users;

namespace FoodCycle.UI.Common;

/// <summary>
/// Oturum açmış kullanıcının ekranlarına verilen bağlam: servisler, oturum ve iletişim kutuları. İzin kümesi yalnızca hangi ekranın ve düğmenin
/// gösterileceğine karar verir; her işlemde yetki Business'ta aktör depodan yeniden yüklenerek denetlenir (FR-02).
/// </summary>
internal sealed class UiContext
{
    public UiContext(AppServices services, AuthenticatedUser user, IUiDialogs dialogs)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        User = user ?? throw new ArgumentNullException(nameof(user));
        Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
    }

    public AppServices Services { get; }

    public AuthenticatedUser User { get; }

    public IUiDialogs Dialogs { get; }

    public int ActorId => User.UserId;

    public bool Can(Permission permission) => User.Permissions.Contains(permission);
}

/// <summary>
/// İletişim kutuları ve giriş pencereleri. Üretimde DevExpress pencereleri (<see cref="XtraDialogs"/>), testlerde kayıt tutan sahte uygulama
/// kullanılır; böylece ekran davranışı kullanıcı etkileşimi beklemeden sınanır.
/// </summary>
internal interface IUiDialogs
{
    void ShowError(IWin32Window? owner, BusinessError error);

    void ShowUnexpected(IWin32Window? owner, Exception exception);

    void ShowInfo(IWin32Window? owner, string title, string message);

    /// <summary>Kullanıcının giderebileceği, iş kuralı dışındaki bir sorunu bildirir (ör. dosyaya yazılamaması).</summary>
    void ShowWarning(IWin32Window? owner, string title, string message);

    bool Confirm(IWin32Window? owner, string title, string message);

    /// <summary>PDF dosyasının adını ve konumunu sorar; vazgeçilirse <c>null</c>. Var olan dosyanın üzerine yazma onayı bu pencerede alınır.</summary>
    string? AskPdfPath(IWin32Window? owner, string title, string suggestedFileName);

    /// <summary>Zorunlu bir açıklama ister (iptal gerekçesi, sorun açıklaması); vazgeçilirse <c>null</c>.</summary>
    string? AskText(IWin32Window? owner, string title, string prompt, int maxLength);

    /// <summary>Başarısız teslimatın kapatılması için gerekçe ve (onay bekleyen teslimde) kurum beyanı ile kaynağını ister.</summary>
    CloseFailedDeliveryInput? AskCloseFailedDelivery(IWin32Window? owner, bool awaitingConfirmation);

    /// <summary>Yeni bağış penceresini açar; bağış kaydedildiyse <c>true</c>.</summary>
    bool ShowNewDonation(IWin32Window? owner, UiContext context);

    /// <summary>Yeni ihtiyaç talebi penceresini açar; talep kaydedildiyse <c>true</c>.</summary>
    bool ShowNewNeedRequest(IWin32Window? owner, UiContext context);

    /// <summary>Yeni kullanıcı penceresini açar; hesap oluşturulduysa <c>true</c>.</summary>
    bool ShowNewUser(IWin32Window? owner, UiContext context);

    void ShowHistory(IWin32Window? owner, string title, IReadOnlyList<Rows.AuditRow> rows);
}

/// <summary>Başarısız teslimat kapatma girdisi (P-6).</summary>
internal sealed record CloseFailedDeliveryInput(string Reason, bool RecipientReportedNotReceived, string? InformationSource);
