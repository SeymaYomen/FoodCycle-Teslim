namespace FoodCycle.Entities.ValueObjects;

/// <summary>
/// Kurgusal düzlemdeki X/Y konumu. Değişmez bir değer nesnesidir: iki konum, koordinatları
/// eşitse eşittir. Koordinatların ölçü birimi tanımlı değildir; mesafe kilometre veya
/// seyahat süresi olarak yorumlanmaz (baseline §5, DD-10).
/// </summary>
public readonly record struct Location
{
    public double X { get; }

    public double Y { get; }

    /// <exception cref="ArgumentOutOfRangeException">Koordinatlardan biri sonlu bir sayı değilse (NaN veya sonsuz).</exception>
    public Location(double x, double y)
    {
        if (!double.IsFinite(x))
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, "X koordinatı sonlu bir sayı olmalıdır.");
        }

        if (!double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, "Y koordinatı sonlu bir sayı olmalıdır.");
        }

        X = x;
        Y = y;
    }

    /// <summary>Bu konum ile <paramref name="other"/> arasındaki düzlemsel (Öklid) mesafe.</summary>
    public double DistanceTo(Location other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
