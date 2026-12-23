using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>
/// Tahsis ve teslimat ekranı. Hangi satırların görüneceğini Business belirler (DD-47 rol kapsamı); hangi düğmelerin görüneceği kullanıcının
/// izinlerinden çıkar: alıcı kurum teklif kabul, ret ve teslim onayı (UC-07, UC-08, UC-13); gönüllü teslim alma ve bırakma (UC-11, UC-12);
/// Admin iptal, sorun kaydı ve başarısız teslimatın kapatılması (UC-16, UC-18, UC-19). Düğmenin etkin olduğu durumlar yalnızca yol gösterir;
/// geçişin geçerliliğini, süre aşımını ve sahipliği Business denetler.
/// </summary>
internal sealed class AllocationsModule : GridModule<AllocationRow>
{
    public const string AcceptText = "Teklifi kabul et";
    public const string RejectText = "Teklifi reddet";
    public const string ConfirmText = "Teslimi onayla";
    public const string PickUpText = "Teslim aldım";
    public const string DropOffText = "Teslim ettim";
    public const string CancelText = "Tahsisi iptal et";
    public const string ProblemText = "Sorun kaydet";
    public const string CloseFailedText = "Başarısız teslimi kapat";
    public const string HistoryText = "İşlem geçmişi";

    private const int MaxReasonLength = 200;

    public AllocationsModule(UiContext context)
        : base(context, TitleFor(context), NoteFor(context), EmptyFor(context))
    {
        if (context.Can(Permission.AcceptProposal))
        {
            AddRowAction(AcceptText, AcceptAsync, row => row.Status == AllocationStatus.Proposed, Icons.Check);
        }

        if (context.Can(Permission.RejectProposal))
        {
            AddRowAction(RejectText, RejectAsync, row => row.Status == AllocationStatus.Proposed, Icons.Close);
        }

        if (context.Can(Permission.ConfirmDelivery))
        {
            AddRowAction(ConfirmText, ConfirmAsync, row => row.Status == AllocationStatus.AwaitingConfirmation, Icons.Check);
        }

        if (context.Can(Permission.ReportPickedUp))
        {
            AddRowAction(PickUpText, PickUpAsync, row => row.Status == AllocationStatus.Assigned, Icons.Box);
        }

        if (context.Can(Permission.ReportDroppedOff))
        {
            AddRowAction(DropOffText, DropOffAsync, row => row.Status == AllocationStatus.PickedUp, Icons.Truck);
        }

        if (context.Can(Permission.CancelAllocation))
        {
            AddRowAction(
                CancelText, CancelAsync, row => row.Status is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned, Icons.Close);
        }

        if (context.Can(Permission.CloseFailedDelivery))
        {
            AddRowAction(ProblemText, ReportProblemAsync, IsStuck, Icons.Warning);
            AddRowAction(CloseFailedText, CloseFailedAsync, IsStuck, Icons.Close);
        }

        if (context.Can(Permission.ViewAllRecords))
        {
            AddRowAction(HistoryText, ShowHistoryAsync, _ => true, Icons.History);
        }

        AddFilters(
            (PendingFilterText, row => row.Status == AllocationStatus.Proposed),
            (ActiveFilterText, row => row.Status is AllocationStatus.Accepted or AllocationStatus.Assigned or AllocationStatus.PickedUp
                or AllocationStatus.AwaitingConfirmation),
            (CompletedFilterText, row => row.Status == AllocationStatus.Delivered),
            (ProblemFilterText, IsProblem),
            (ClosedFilterText, row => row.Status is AllocationStatus.Rejected or AllocationStatus.Cancelled or AllocationStatus.Expired));
        EnableDetails();
    }

    public const string PendingFilterText = "Yanıt bekleyen";
    public const string ActiveFilterText = "Devam eden";
    public const string CompletedFilterText = "Tamamlanan";
    public const string ProblemFilterText = "Sorunlu";
    public const string ClosedFilterText = "Kapanan";

    /// <summary>Sorunlu: süresi dolmuş ama işlenmemiş, sorun kaydı olan veya başarısız teslimat olarak kapanmış tahsis.</summary>
    internal static bool IsProblem(AllocationRow row) =>
        row.IsOverdueUnprocessed || row.HasProblemReport || row.Status == AllocationStatus.DeliveryFailed;

    protected override RecordDetail? Describe(AllocationRow row) => DescribeAllocation(row, includeTimeline: true);

    /// <summary>Tahsis ayrıntısı. Adresler yalnızca Business görünümünde doluysa (rol kapsamı, DD-49) gösterilir.</summary>
    internal static RecordDetail DescribeAllocation(AllocationRow row, bool includeTimeline)
    {
        var fields = new List<DetailField>
        {
            new("Ürün", $"{row.ProductName} ({row.Category})"),
            new("Miktar", $"{row.Quantity:#,##0.###} {row.Unit}"),
            new("Bağışçı kurum → alıcı kurum", $"{row.DonorOrganization} → {row.RecipientOrganization}"),
            new("Öncelik ve X/Y mesafe", $"{row.Priority} · {row.Distance:0.##} (koordinat farkı, kilometre değil)"),
            new("Kalem no / talep no", $"{row.DonationItemId} / {row.NeedRequestId}")
        };
        if (row.Status is AllocationStatus.Proposed or AllocationStatus.Accepted or AllocationStatus.Assigned)
        {
            fields.Add(new("Etkin son tarih", row.EffectiveDeadline.ToString(TimeDisplay.DateTimeFormat)
                + (row.IsOverdueUnprocessed ? " · süresi doldu, işlenmedi" : "")));
        }

        fields.Add(new("Rezervasyon sonu", row.ReservedUntil.ToString(TimeDisplay.DateTimeFormat)));
        if (row.VolunteerId is { } volunteer)
        {
            fields.Add(new("Gönüllü no", volunteer.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(row.PickupAddress))
        {
            fields.Add(new("Alış adresi", row.PickupAddress));
        }

        if (!string.IsNullOrWhiteSpace(row.DropOffAddress))
        {
            fields.Add(new("Teslim adresi", row.DropOffAddress));
        }

        if (row.HasProblemReport)
        {
            fields.Add(new("Sorun kaydı", "Var (yönetici tarafından girildi; durumu değiştirmez)"));
        }

        return new RecordDetail(
            $"Tahsis {row.Id}",
            row.StatusText,
            row.Tone,
            fields,
            includeTimeline ? DeliveryTimeline.For(row) : null,
            DeliveryTimeline.NextStep(row));
    }

    protected override int KeyOf(AllocationRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<AllocationRow>> LoadRows()
    {
        var result = Context.Services.AllocationQueries.ListAllocations(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<AllocationRow>>.Success(result.Value.OrderByDescending(a => a.Id).Select(AllocationRow.From).ToList())
            : OperationResult<IReadOnlyList<AllocationRow>>.Failure(result.Error!);
    }

    protected override void ConfigureView()
    {
        // Adresler Business'ta rol kapsamına göre doldurulur (DD-49); burada yalnızca her zaman boş kalacak sütun gösterilmez.
        var seesBoth = Context.Can(Permission.ViewAllRecords) || Context.Can(Permission.ReportPickedUp);
        var columns = new List<string>
        {
            nameof(AllocationRow.Id), nameof(AllocationRow.StatusText), nameof(AllocationRow.ProductName), nameof(AllocationRow.Quantity),
            nameof(AllocationRow.Unit)
        };

        // Kullanıcının kendi kurumu her satırda aynıdır; sütun yerine karşı taraf gösterilir (kendi kurumu ayrıntı panelindedir).
        AddIf(!Context.Can(Permission.ViewOwnDonations) || seesBoth, nameof(AllocationRow.DonorOrganization));
        AddIf(!Context.Can(Permission.ViewOwnNeedRequests) || seesBoth, nameof(AllocationRow.RecipientOrganization));
        AddIf(true, nameof(AllocationRow.Priority));
        AddIf(true, nameof(AllocationRow.EffectiveDeadline));
        AddIf(seesBoth || Context.Can(Permission.ViewOwnDonations), nameof(AllocationRow.PickupAddress));
        AddIf(seesBoth || Context.Can(Permission.ViewOwnNeedRequests), nameof(AllocationRow.DropOffAddress));
        Ui.ShowColumns(View, [.. columns]);
        View.RowStyle += HighlightOverdue;

        void AddIf(bool condition, string field)
        {
            if (condition)
            {
                columns.Add(field);
            }
        }
    }

    protected override void UpdateColumns() =>
        Ui.ToggleColumn(View, nameof(AllocationRow.OverdueWarning), Rows.Any(row => row.OverdueWarning.Length > 0), visibleIndex: 2);

    internal Task AcceptAsync(AllocationRow row) =>
        ExecuteAsync(() => Context.Services.Allocations.AcceptProposal(Context.ActorId, row.Id), $"Tahsis {row.Id} kabul edildi; gönüllü ataması bekleniyor.");

    internal async Task RejectAsync(AllocationRow row)
    {
        if (!Context.Dialogs.Confirm(
                FindForm(),
                "Teklifi reddet",
                $"{row.Quantity:#,##0.###} {row.Unit} {row.ProductName} teklifi reddedilsin mi?\n\nReddedilen aynı bağış kalemi ve talep eşleşmesi "
                + "otomatik eşleştirmede yeniden önerilmez."))
        {
            return;
        }

        await ExecuteAsync(() => Context.Services.Allocations.RejectProposal(Context.ActorId, row.Id), $"Tahsis {row.Id} reddedildi.");
    }

    internal async Task ConfirmAsync(AllocationRow row)
    {
        if (!Context.Dialogs.Confirm(
                FindForm(),
                "Teslimi onayla",
                $"{row.Quantity:#,##0.###} {row.Unit} {row.ProductName} kurumunuza teslim edildi mi?\n\nOnaylanan miktar talebinizden düşülür."))
        {
            return;
        }

        DeliveryConfirmationResult? confirmation = null;
        var succeeded = await ExecuteAsync(
            () =>
            {
                var result = Context.Services.Deliveries.ConfirmDelivery(Context.ActorId, row.Id);
                if (!result.IsSuccess)
                {
                    return OperationResult.Failure(result.Error!);
                }

                confirmation = result.Value;
                return OperationResult.Success();
            },
            $"Tahsis {row.Id} teslimi onaylandı.");
        if (succeeded && confirmation is { NeedRequestClosed: true })
        {
            Ui.ShowSuccess(StatusLabel, $"Tahsis {row.Id} teslimi onaylandı. Talep {row.NeedRequestId} tamamen karşılandı ve kapandı.");
        }
    }

    internal async Task PickUpAsync(AllocationRow row)
    {
        if (!Context.Dialogs.Confirm(
                FindForm(),
                "Teslim alma kaydı",
                $"{row.Quantity:#,##0.###} {row.Unit} {row.ProductName} ürününü {row.DonorOrganization} kurumundan fiziksel olarak teslim aldınız mı?\n\n"
                + "Bu kaydı yalnızca gıdayı gerçekten teslim aldıktan sonra yapın."))
        {
            return;
        }

        await ExecuteAsync(() => Context.Services.Deliveries.ReportPickedUp(Context.ActorId, row.Id), $"Tahsis {row.Id} teslim alındı olarak kaydedildi.");
    }

    internal Task DropOffAsync(AllocationRow row) =>
        ExecuteAsync(
            () => Context.Services.Deliveries.ReportDroppedOff(Context.ActorId, row.Id),
            $"Tahsis {row.Id} kuruma bırakıldı; alıcı kurumun onayı bekleniyor.");

    internal async Task CancelAsync(AllocationRow row)
    {
        var reason = Context.Dialogs.AskText(FindForm(), "Tahsisi iptal et", $"Tahsis {row.Id} için iptal gerekçesi:", MaxReasonLength);
        if (reason is null)
        {
            return;
        }

        await ExecuteAsync(() => Context.Services.Allocations.CancelAllocation(Context.ActorId, row.Id, reason), $"Tahsis {row.Id} iptal edildi.");
    }

    internal async Task ReportProblemAsync(AllocationRow row)
    {
        var description = Context.Dialogs.AskText(
            FindForm(),
            "Teslimat sorunu kaydet",
            $"Tahsis {row.Id} için sorun açıklaması (tahsisin durumu değişmez):",
            MaxReasonLength);
        if (description is null)
        {
            return;
        }

        await ExecuteAsync(
            () => Context.Services.Allocations.ReportDeliveryProblem(Context.ActorId, row.Id, description),
            $"Tahsis {row.Id} için sorun kaydedildi.");
    }

    internal async Task CloseFailedAsync(AllocationRow row)
    {
        var input = Context.Dialogs.AskCloseFailedDelivery(FindForm(), row.Status == AllocationStatus.AwaitingConfirmation);
        if (input is null)
        {
            return;
        }

        await ExecuteAsync(
            () => Context.Services.Allocations.CloseFailedDelivery(
                Context.ActorId, row.Id, input.Reason, input.RecipientReportedNotReceived, input.InformationSource),
            $"Tahsis {row.Id} başarısız teslim olarak kapatıldı. Miktar stoğa dönmez; talebin açık kapasitesi yeniden açılır.");
    }

    internal async Task ShowHistoryAsync(AllocationRow row)
    {
        var result = await UiOperation.RunAsync(
            this,
            () => Context.Services.AuditLog.ListEntityHistory(Context.ActorId, AuditEntityTypes.Allocation, row.Id));
        if (IsClosed)
        {
            return;
        }

        if (!result.IsSuccess)
        {
            Context.Dialogs.ShowError(FindForm(), result.Error!);
            return;
        }

        Context.Dialogs.ShowHistory(FindForm(), $"Tahsis {row.Id} işlem geçmişi", result.Value.Select(AuditRow.From).ToList());
    }

    private static bool IsStuck(AllocationRow row) =>
        row.Status is AllocationStatus.PickedUp or AllocationStatus.AwaitingConfirmation;

    private void HighlightOverdue(object sender, RowStyleEventArgs e)
    {
        if (e.RowHandle >= 0 && View.GetRow(e.RowHandle) is AllocationRow { IsOverdueUnprocessed: true })
        {
            e.Appearance.BackColor = Ui.WarningBack;
            e.HighPriority = true;
        }
    }

    private static string TitleFor(UiContext context) =>
        context.Can(Permission.ViewAllRecords) ? "Tahsisler ve teslimatlar"
        : context.Can(Permission.AcceptProposal) ? "Teklifler ve teslimatlar"
        : context.Can(Permission.ReportPickedUp) ? "Görevlerim"
        : "Tahsislerim";

    private static string EmptyFor(UiContext context) =>
        context.Can(Permission.ViewAllRecords) ? "Henüz tahsis yok. Eşleştirme ekranından öneri oluşturulduğunda burada listelenir."
        : context.Can(Permission.AcceptProposal) ? "Kurumunuza henüz teklif yapılmadı. Eşleştirme sonrası teklifler burada görünür."
        : context.Can(Permission.ReportPickedUp) ? "Üstlendiğiniz görev yok. \"Açık görevler\" ekranından bir görev üstlenebilirsiniz."
        : "Bağışlarınız için henüz tahsis yok.";

    private static string NoteFor(UiContext context)
    {
        const string overdue = "Sarı satır: rezervasyon süresi dolmuş, henüz işlenmemiş tahsis; ilk ilgili işlemde \"Süresi doldu\" durumuna geçer.";
        if (context.Can(Permission.ViewAllRecords))
        {
            return overdue + " Başarısız teslimde miktar stoğa dönmez.";
        }

        if (context.Can(Permission.AcceptProposal))
        {
            return "Teklifleri süresi içinde yanıtlayın; gıda kurumunuza bırakıldığında teslimi onaylayın. " + overdue;
        }

        if (context.Can(Permission.ReportPickedUp))
        {
            return "Gıdayı fiziksel olarak teslim aldığınız anda \"Teslim aldım\" kaydını yapın. Kayıt yapılmadan rezervasyon süresi dolarsa "
                + "tahsis \"Süresi doldu\" olabilir ve miktar yeniden önerilebilir; yazılım fiziksel teslim almayı doğrulayamaz (R-11).";
        }

        return overdue;
    }
}
