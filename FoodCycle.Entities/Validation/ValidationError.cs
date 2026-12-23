namespace FoodCycle.Entities.Validation;

/// <summary>
/// Tek bir doğrulama hatası. <paramref name="Field"/> hatanın ilişkili olduğu özelliğin adıdır
/// (<c>nameof</c> ile üretilir); <paramref name="Message"/> kullanıcıya gösterilebilecek Türkçe iletidir.
/// </summary>
public readonly record struct ValidationError(string Field, string Message);
