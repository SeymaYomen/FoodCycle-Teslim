namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// Veri tabanı dosyasının türü (Faz 4, P-17). Tür, dosya oluşturulurken <c>DatabaseInfo</c> tablosuna yazılır ve sonradan değişmez;
/// farklı türle açma girişimi reddedilir. Böylece demo verisi gerçek veri tabanına karışamaz.
/// </summary>
public enum SqliteDatabaseKind
{
    /// <summary>Gerçek kullanım için veri tabanı. Demo kullanıcı eklemeye izin vermez.</summary>
    Production,

    /// <summary>Demo ve sunum veri tabanı. Demo kullanıcı eklemeye izin verir.</summary>
    Demo
}
