using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Data;

namespace Racha.Api.Visits;

/// <summary>
/// Soma as visitas de cada dia que já terminou, a partir dos registros de acesso sem o final do
/// IP, e guarda só os totais (<see cref="DailyVisit"/>). Quem já tem o app guardado no aparelho
/// abre as páginas pelo cache, sem pedir ao servidor: o número fica mais perto de "aparelhos
/// novos" do que de todas as visitas.
/// </summary>
public sealed class VisitTotals(RachaDbContext db, IOptions<VisitsOptions> options, TimeProvider time)
{
    /// <summary>Soma os dias que terminaram e ainda não têm totais. Devolve quantos dias somou.</summary>
    public async Task<int> SummarizeAsync(CancellationToken cancellationToken)
    {
        var directory = options.Value.LogDirectory;
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return 0;
        }
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var yesterday = today.AddDays(-1);
        var counted = (await db.DailyVisits.Where(v => v.Page == VisitPages.Total).Select(v => v.Day).ToListAsync(cancellationToken))
            .ToHashSet();
        // Ontem já foi somado: os dias de antes também foram, ou já saíram dos registros
        if (counted.Contains(yesterday))
        {
            return 0;
        }

        var pages = new Dictionary<(DateOnly Day, string Page), (int Views, HashSet<string> Visitors)>();
        foreach (var view in AccessLog.ReadLines(directory).Select(AccessLog.Parse).OfType<AccessLog.PageView>())
        {
            if (view.Day >= today || counted.Contains(view.Day))
            {
                continue;
            }
            Add(pages, (view.Day, view.Page), view.Visitor);
            Add(pages, (view.Day, VisitPages.Total), view.Visitor);
        }
        // Um dia sem nenhuma visita também fica marcado como somado
        if (!pages.ContainsKey((yesterday, VisitPages.Total)))
        {
            pages[(yesterday, VisitPages.Total)] = (0, []);
        }

        db.DailyVisits.AddRange(pages.Select(entry => new DailyVisit
        {
            Day = entry.Key.Day,
            Page = entry.Key.Page,
            Views = entry.Value.Views,
            Visitors = entry.Value.Visitors.Count,
        }));
        await db.SaveChangesAsync(cancellationToken);
        return pages.Keys.Select(key => key.Day).Distinct().Count();
    }

    private static void Add(Dictionary<(DateOnly, string), (int Views, HashSet<string> Visitors)> pages, (DateOnly, string) key, string visitor)
    {
        var (views, visitors) = pages.TryGetValue(key, out var found) ? found : (0, new HashSet<string>());
        visitors.Add(visitor);
        pages[key] = (views + 1, visitors);
    }
}
