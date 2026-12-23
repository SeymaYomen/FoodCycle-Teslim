using FoodCycle.Business.Common;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>
/// UC-09 / FR-13: Admin eşleştirmeyi başlatır ve oluşan önerileri görür. Uygunluk, sıralama (öncelik → X/Y mesafe → talep zamanı → talep no →
/// kalem no), reddedilen eşleşmelerin elenmesi ve süre aşımı Business'tadır (MatchingService); burada yalnızca sonuç gösterilir.
/// </summary>
internal sealed class MatchingModule : GridModule<ProposalRow>
{
    public const string RunText = "Eşleştirmeyi çalıştır";

    private IReadOnlyList<ProposalRow> _lastProposals = [];

    public MatchingModule(UiContext context)
        : base(
            context,
            "Eşleştirme",
            "Eşleştirme uygun bağış kalemlerini açık taleplere kural tabanlı ve belirlenimci olarak önerir. Sıra: öncelik, X/Y mesafe (kilometre "
            + "değildir), talep zamanı, talep no, kalem no. Reddedilmiş kalem–talep eşleşmesi yeniden önerilmez. Eşleştirmeden önce süresi dolmuş "
            + "tahsisler işlenir. Öneriler alıcı kurumun kabulüne sunulur.",
            "\"Eşleştirmeyi çalıştır\" düğmesine basın; oluşan öneriler ve gerekçeleri burada listelenir.")
    {
        AddCommand(RunText, RunMatchingAsync, Icons.Play);
        EnableDetails("Eşleştirmeyi çalıştırdıktan sonra bir öneri seçin; neden önerildiği burada açıklanır.");
    }

    public const string RankingExplanation =
        "Uygun kalem–talep çiftleri şu sırayla değerlendirilir: öncelik (yüksek önce), X/Y mesafe (yakın önce), talep zamanı (erken önce), "
        + "talep no ve kalem no. Önerilen miktar, kalemin o andaki kullanılabilir miktarı ile talebin açık kapasitesinden küçük olanıdır; aynı "
        + "çalıştırmada önerilen miktar sonraki çiftlerden düşülür.";

    public const string EligibilityExplanation =
        "Uygunluk koşulları: aynı kategori ve ürün adı, aynı birim, kalemin saklama koşulunun talepte kabul edilmesi, talebin ve kalemin son "
        + "tarihlerinin geçmemiş olması, bu kalem–talep eşleşmesinin daha önce reddedilmemiş olması ve iki hesabın da etkin olması.";

    protected override RecordDetail? Describe(ProposalRow row)
    {
        var fields = new List<DetailField>
        {
            new("İhtiyaç talebi", $"Talep {row.NeedRequestId} · {row.RecipientOrganization}"),
            new("Kullanılan bağış kalemi", $"Kalem {row.DonationItemId} · {row.ProductName} · {row.DonorOrganization}"),
            new("Önerilen miktar", $"{row.Quantity:#,##0.###} {row.Unit}"),
            new("Öncelik", row.Priority),
            new("X/Y mesafe", $"{row.Distance:0.##} (kurgusal düzlemde koordinat farkı; kilometre veya süre değildir)"),
            new("Talep zamanı", row.NeedCreatedAt.ToString(TimeDisplay.DateTimeFormat)),
            new("Rezervasyon sonu", row.ReservedUntil.ToString(TimeDisplay.DateTimeFormat))
        };
        if (row.EffectiveDeadline is { } deadline)
        {
            fields.Add(new("Etkin son tarih (rezervasyon, teslim son tarihi ve son kullanmadan en erkeni)", deadline.ToString(TimeDisplay.DateTimeFormat)));
        }

        return new RecordDetail(
            $"Öneri · tahsis {row.AllocationId}",
            DisplayNames.Of(Entities.Allocations.AllocationStatus.Proposed),
            StatusTone.Pending,
            fields,
            NextStep: "Teklif alıcı kurumun kabulüne sunuldu; rezervasyon sonuna kadar kabul veya ret bekleniyor.",
            Explanation: RankingExplanation + " " + EligibilityExplanation);
    }

    internal string Summary => StatusLabel.Text;

    protected override int KeyOf(ProposalRow row) => row.AllocationId;

    protected override OperationResult<IReadOnlyList<ProposalRow>> LoadRows() =>
        OperationResult<IReadOnlyList<ProposalRow>>.Success(_lastProposals);

    internal async Task RunMatchingAsync()
    {
        var outcome = await UiOperation.RunAsync(this, Run);
        if (IsClosed)
        {
            return;
        }

        if (!outcome.IsSuccess)
        {
            Ui.ShowError(StatusLabel, ErrorTexts.Title(outcome.Error!.Code) + ": " + outcome.Error.Message);
            Context.Dialogs.ShowError(FindForm(), outcome.Error);
            return;
        }

        var (proposals, expiredCount) = outcome.Value;
        _lastProposals = proposals;
        await RefreshDataAsync();
        if (IsClosed)
        {
            return;
        }

        var expiredText = expiredCount == 0 ? "" : $" Eşleştirmeden önce {expiredCount} tahsisin süresi doldu ve işlendi.";
        Ui.ShowSuccess(
            StatusLabel,
            (proposals.Count == 0 ? "Yeni öneri oluşmadı (uygun kalem veya açık kapasite yok)." : $"{proposals.Count} öneri oluşturuldu.") + expiredText);
    }

    private OperationResult<(IReadOnlyList<ProposalRow> Proposals, int ExpiredCount)> Run()
    {
        var run = Context.Services.Matching.RunMatching(Context.ActorId);
        if (!run.IsSuccess)
        {
            return OperationResult<(IReadOnlyList<ProposalRow>, int)>.Failure(run.Error!);
        }

        // Kurum ve ürün adları için oluşan tahsislerin salt okunur görünümü okunur (hesap yapılmaz).
        var views = Context.Services.AllocationQueries.ListAllocations(Context.ActorId);
        var byId = views.IsSuccess ? views.Value.ToDictionary(view => view.Id) : [];
        var rows = run.Value.Proposals
            .Select(proposal =>
            {
                byId.TryGetValue(proposal.AllocationId, out var view);
                return new ProposalRow
                {
                    AllocationId = proposal.AllocationId,
                    ProductName = view?.ProductName ?? "",
                    DonorOrganization = view?.DonorOrganizationName ?? "",
                    RecipientOrganization = view?.RecipientOrganizationName ?? "",
                    DonationItemId = proposal.DonationItemId,
                    NeedRequestId = proposal.NeedRequestId,
                    Quantity = proposal.Quantity,
                    Unit = view is null ? "" : DisplayNames.Of(view.Unit),
                    Priority = DisplayNames.Of(proposal.Priority),
                    Distance = proposal.Distance,
                    NeedCreatedAt = TimeDisplay.ToLocal(proposal.NeedCreatedAt),
                    ReservedUntil = TimeDisplay.ToLocal(proposal.ReservedUntil),
                    EffectiveDeadline = view is null ? null : TimeDisplay.ToLocal(view.EffectiveDeadline),
                    Reason = ReasonText(proposal.Priority, proposal.Distance, proposal.NeedCreatedAt)
                };
            })
            .ToList();
        return OperationResult<(IReadOnlyList<ProposalRow>, int)>.Success((rows, run.Value.ExpiredBeforeMatching.Count));
    }

    /// <summary>
    /// FR-14: önerinin sıralamada kullanılan değerleri tek cümlede. Mesafe kurgusal X/Y düzlemindedir; birim veya süre eklenmez (NFR-10).
    /// </summary>
    internal static string ReasonText(Entities.Requests.Priority priority, double distance, DateTime needCreatedAtUtc) =>
        $"Öncelik: {DisplayNames.Of(priority)}; X/Y mesafe: {distance:0.##} (kilometre değil); "
        + $"talep zamanı: {TimeDisplay.ToLocal(needCreatedAtUtc).ToString(TimeDisplay.DateTimeFormat)}";
}
