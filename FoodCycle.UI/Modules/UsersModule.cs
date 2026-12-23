using FoodCycle.Business.Common;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Modules;

/// <summary>UC-15 / FR-04, DD-49: Admin kullanıcıları listeler, oluşturur, etkinleştirir ve pasifleştirir.</summary>
internal sealed class UsersModule : GridModule<UserRow>
{
    public const string ActivateText = "Etkinleştir";
    public const string DeactivateText = "Pasifleştir";
    public const string NewUserText = "Yeni kullanıcı";

    public UsersModule(UiContext context)
        : base(
            context,
            "Kullanıcılar",
            "Kurumlar ve kullanıcılar yalnızca yönetici tarafından oluşturulur, etkinleştirilir veya pasifleştirilir; dışarıdan kayıt ve ayrı bir "
            + "onay durumu yoktur. Pasif kullanıcı giriş yapamaz ve işlem başlatamaz. Pasifleştirme mevcut tahsisleri iptal etmez. Yönetici kendi "
            + "hesabını pasifleştiremez.")
    {
        AddCommand(NewUserText, CreateUserAsync);
        AddRowAction(ActivateText, ActivateAsync, row => !row.IsActive, Icons.Check);
        AddRowAction(DeactivateText, DeactivateAsync, row => row.IsActive, Icons.Close);
        AddFilters(("Aktif", row => row.IsActive), ("Pasif", row => !row.IsActive));
    }

    protected override int KeyOf(UserRow row) => row.Id;

    protected override OperationResult<IReadOnlyList<UserRow>> LoadRows()
    {
        var result = Context.Services.Users.ListUsers(Context.ActorId);
        return result.IsSuccess
            ? OperationResult<IReadOnlyList<UserRow>>.Success(result.Value.Select(UserRow.From).ToList())
            : OperationResult<IReadOnlyList<UserRow>>.Failure(result.Error!);
    }

    internal async Task CreateUserAsync()
    {
        if (Context.Dialogs.ShowNewUser(FindForm(), Context))
        {
            Ui.ShowSuccess(StatusLabel, "Hesap oluşturuldu.");
            await RefreshAndRevealNewAsync();
        }
    }

    internal Task ActivateAsync(UserRow row) =>
        ExecuteAsync(() => Context.Services.Users.Activate(Context.ActorId, row.Id), $"{row.Name} etkinleştirildi.");

    internal async Task DeactivateAsync(UserRow row)
    {
        if (!Context.Dialogs.Confirm(
                FindForm(),
                "Kullanıcıyı pasifleştir",
                $"{row.Name} ({row.Email}) pasifleştirilsin mi?\n\nKullanıcı giriş yapamaz; üzerindeki tahsisler kendiliğinden iptal edilmez."))
        {
            return;
        }

        await ExecuteAsync(() => Context.Services.Users.Deactivate(Context.ActorId, row.Id), $"{row.Name} pasifleştirildi.");
    }
}
