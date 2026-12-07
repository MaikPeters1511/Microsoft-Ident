using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public static class AllSessions
{
    /// <summary>
    /// Alle Konten in einer Anweisung, also alle oder keines. Auch der ConcurrencyStamp: Sonst könnte eine gerade
    /// laufende Änderung den alten Security Stamp zurückschreiben und eine beendete Sitzung wiederbeleben.
    /// </summary>
    public static Task<int> EndAsync(AppDbContext database) => database.Database.ExecuteSqlRawAsync(
        "UPDATE \"AspNetUsers\" SET \"SecurityStamp\" = upper(replace(gen_random_uuid()::text, '-', '')), "
        + "\"ConcurrencyStamp\" = gen_random_uuid()::text");
}
