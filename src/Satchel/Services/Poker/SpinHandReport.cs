using System.Globalization;
using System.Net;
using System.Text;

namespace Satchel.Services.Poker;

/// <summary>What the report covers: games, tournaments with hands, hands, the dates, and tournaments still waiting to be worked out again.</summary>
public sealed record SpinHandReportInfo(int Games, int WithHands, int Hands, DateTime? From, DateTime? To, int Waiting);

/// <summary>
/// Every starting hand with its suits as a PDF (1.5.0). The grid of all 1,326 used to sit on the bucket list and slowed the
/// app down; now it's made when you ask for it, from every session (no period, buy-in, site or bankroll left out): a page
/// for the pots won, one for how often each was dealt, then every hand with each of its suits' counts. A4 landscape.
/// </summary>
public static class SpinHandReport
{
    private const string Won = "30,150,84";      // green
    private const string Dealt = "14,138,155";   // teal

    public static string Html(IReadOnlyList<SpinComboHand> hands, SpinHandReportInfo info, DateTime made)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        string N(int n) => n.ToString("#,0", CultureInfo.CurrentCulture);
        var every = hands.SelectMany(h => h.Combos).ToList();
        int won = every.Count(c => c.IsWon), dealt = every.Count(c => c.IsDealt);
        int handsWon = hands.Count(h => h.WonCombos > 0), complete = hands.Count(h => h.Complete);
        var span = info.From is { } f && info.To is { } t ? $"{f.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} – {t.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : "";
        var cover = $"From every session: {N(info.Games)} games, {N(info.WithHands)} with hand histories, {N(info.Hands)} hands" + (span.Length > 0 ? " · " + span : "");
        var sb = new StringBuilder();
        sb.Append("""
<!doctype html><html><head><meta charset="utf-8"><title>Every starting hand</title><style>
@page { size: A4 landscape; margin: 0 }
*{box-sizing:border-box}
html,body{margin:0;background:#fff}
body{font-family:"Segoe UI",system-ui,sans-serif;color:#1f2328;-webkit-print-color-adjust:exact;print-color-adjust:exact}
.page{width:1122px;height:793px;padding:22px 30px;overflow:hidden;page-break-after:always;position:relative}
.flow{width:1122px;padding:22px 30px;box-decoration-break:clone;-webkit-box-decoration-break:clone}
h1{font-size:21px;margin:0;font-weight:600}
h2{font-size:15px;margin:0 0 2px;font-weight:600}
.sub{color:#5b6470;font-size:11px;margin:2px 0 0}
.top{display:flex;justify-content:space-between;align-items:flex-end;margin-bottom:10px}
.stats{display:flex;gap:16px;font-size:11px;color:#5b6470;text-align:right}
.stats b{display:block;font-size:15px;color:#1f2328}
.legend{display:flex;gap:12px;align-items:center;font-size:10px;color:#5b6470;margin:4px 0 8px}
.legend i{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:4px;vertical-align:-1px}
.grid{display:grid;grid-template-columns:16px repeat(13,1fr);grid-auto-rows:46px;gap:3px}
.rank{font-size:10px;font-weight:700;color:#5b6470;display:flex;align-items:center;justify-content:center}
.rank.col{height:14px}
.grid .corner{height:14px}
.cell{border-radius:5px;background:#f1f3f5;display:flex;align-items:center;gap:4px;padding:3px 4px;overflow:hidden}
.cell.done{background:rgba(30,150,84,.16)}
.cell .t{flex:1;min-width:0;line-height:1.15}
.cell .n{font-size:11.5px;font-weight:700}
.cell .c{font-size:9px;color:#5b6470}
.cell.done .c{color:#14713f;font-weight:600}
.suits{display:grid;grid-template-columns:repeat(4,8px);grid-template-rows:repeat(4,8px);gap:2px;flex:none}
.suits span{border-radius:2px}
.s0{background:#fff;box-shadow:inset 0 0 0 1px #cfd5dc}
.s1{background:#c3c9d1}
.note{font-size:10px;color:#5b6470;margin-top:8px}
.warn{color:#9a5b00}
.cols{column-count:2;column-gap:26px;font-size:10px}
.h{break-inside:avoid;padding:4px 0 5px;border-bottom:1px solid #e3e7eb}
.h .head{display:flex;gap:10px;align-items:baseline}
.h .name{font-weight:700;font-size:12px;width:34px}
.h .figs{color:#5b6470}
.h .figs b{color:#1f2328;font-weight:600}
.h .cs{display:flex;flex-wrap:wrap;gap:3px 9px;margin-top:2px;padding-left:44px}
.h .cs span{white-space:nowrap}
.red{color:#c62828}
.h .cs .won{color:#14713f;font-weight:600}
.h .cs .no{color:#9aa2ab}
.foot{position:absolute;bottom:12px;left:30px;right:30px;font-size:9px;color:#8a929c;display:flex;justify-content:space-between}
</style></head><body>
""");

        // ----- the two grids -----
        void Grid(bool dealtMode)
        {
            int most = Math.Max(1, every.Select(c => dealtMode ? c.Dealt : c.Won).DefaultIfEmpty(0).Max());
            sb.Append("<div class=\"page\"><div class=\"top\"><div>");
            sb.Append(dealtMode ? "<h1>Every starting hand — dealt</h1>" : "<h1>Every starting hand — pots won</h1>");
            sb.Append($"<div class=\"sub\">{E(cover)}</div></div><div class=\"stats\">");
            if (dealtMode)
            {
                sb.Append($"<div><b>{N(dealt)} of 1,326</b>dealt at least once</div>");
                sb.Append($"<div><b>{N(1326 - dealt)}</b>never dealt yet</div>");
                sb.Append($"<div><b>{hands.Count(h => h.DealtCombos == h.Combos.Count)} of 169</b>dealt in every suit</div>");
            }
            else
            {
                sb.Append($"<div><b>{N(won)} of 1,326</b>won a pot with</div>");
                sb.Append($"<div><b>{handsWon} of 169</b>hands won with at least once</div>");
                sb.Append($"<div><b>{complete}</b>won in every suit</div>");
            }
            sb.Append("</div></div><div class=\"legend\">");
            sb.Append(dealtMode
                ? $"<span><i style=\"background:rgba({Dealt},.35)\"></i>dealt now and then</span><span><i style=\"background:rgba({Dealt},1)\"></i>dealt the most</span><span><i class=\"s0\"></i>not dealt yet</span>"
                : $"<span><i style=\"background:rgba({Won},.6)\"></i>won a pot with it</span><span><i style=\"background:rgba({Won},1)\"></i>won the most often</span><span><i class=\"s1\"></i>dealt, not won yet</span><span><i class=\"s0\"></i>not dealt yet</span>");
            sb.Append("<span>Each hand's square of suits: the row is the higher card's suit, the column the lower card's (♠ ♥ ♦ ♣). Pairs on the diagonal, suited above it, offsuit below.</span></div>");
            sb.Append("<div class=\"grid\"><div class=\"corner\"></div>");
            foreach (var r in SpinBucket.Ranks) sb.Append($"<div class=\"rank col\">{r}</div>");
            for (int row = 0; row < 13; row++)
            {
                sb.Append($"<div class=\"rank\">{SpinBucket.Ranks[row]}</div>");
                for (int col = 0; col < 13; col++)
                {
                    var h = hands.FirstOrDefault(x => x.Row == row && x.Column == col);
                    if (h == null) { sb.Append("<div class=\"cell\"></div>"); continue; }
                    bool done = !dealtMode && h.Complete;
                    var count = dealtMode ? (h.Dealt > 0 ? N(h.Dealt) : "—") : $"{h.WonCombos}/{h.Combos.Count}";
                    sb.Append($"<div class=\"cell{(done ? " done" : "")}\"><div class=\"t\"><div class=\"n\">{E(h.Hand)}</div><div class=\"c\">{count}</div></div><div class=\"suits\">");
                    var at = h.Combos.ToDictionary(c => (c.SuitRow, c.SuitColumn));
                    for (int sr = 0; sr < 4; sr++)
                        for (int sc = 0; sc < 4; sc++)
                        {
                            if (!at.TryGetValue((sr, sc), out var c)) { sb.Append("<span></span>"); continue; }
                            int n = dealtMode ? c.Dealt : c.Won;
                            var title = E($"{c.Text}: {c.CountsText}");
                            if (n > 0)
                            {
                                double strength = Math.Sqrt((double)n / most);
                                double alpha = dealtMode ? 0.3 + 0.7 * strength : 0.55 + 0.45 * strength;
                                sb.Append($"<span title=\"{title}\" style=\"background:rgba({(dealtMode ? Dealt : Won)},{alpha.ToString("0.00", CultureInfo.InvariantCulture)})\"></span>");
                            }
                            else sb.Append($"<span title=\"{title}\" class=\"{(!dealtMode && c.Dealt > 0 ? "s1" : "s0")}\"></span>");
                        }
                    sb.Append("</div></div>");
                }
            }
            sb.Append("</div>");
            if (info.Waiting > 0)
                sb.Append($"<div class=\"note warn\">{N(info.Waiting)} tournament{(info.Waiting == 1 ? "'s hands aren't" : "s' hands aren't")} counted yet: they're being worked out again in the background (open Spin &amp; Go and make the report again later).</div>");
            sb.Append($"<div class=\"foot\"><span>Satchel · Spin &amp; Go · every starting hand</span><span>Made {E(made.ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture))}</span></div></div>");
        }
        Grid(dealtMode: false);
        Grid(dealtMode: true);

        // ----- hand by hand -----
        sb.Append("<div class=\"flow\"><h2>Hand by hand</h2><div class=\"sub\" style=\"margin-bottom:8px\">Dealt, pots won (and the share), big blinds won or lost, and each of its suits: dealt · won. Green = won a pot with it.</div><div class=\"cols\">");
        foreach (var h in hands)
        {
            double net = h.Combos.Sum(c => c.NetBb);
            var share = h.Dealt > 0 ? ((double)h.Won / h.Dealt).ToString("P0", CultureInfo.CurrentCulture) : "—";
            var bb = Math.Abs(net) < 0.05 ? "0 bb" : $"{(net > 0 ? "+" : "−")}{Math.Abs(net).ToString("0.#", CultureInfo.CurrentCulture)} bb";
            var first = h.Combos.Where(c => c.FirstWon != null).Select(c => c.FirstWon!.Value).DefaultIfEmpty().Min();
            sb.Append($"<div class=\"h\"><div class=\"head\"><span class=\"name\">{E(h.Hand)}</span><span class=\"figs\">dealt <b>{N(h.Dealt)}</b> · pots won <b>{N(h.Won)}</b> ({share}) · <b>{bb}</b> · suits won <b>{h.WonCombos}/{h.Combos.Count}</b>");
            if (first != default) sb.Append($" · first won {E(first.ToString("d MMM yyyy", CultureInfo.CurrentCulture))}");
            sb.Append("</span></div><div class=\"cs\">");
            foreach (var c in h.Combos)
            {
                var cls = c.IsWon ? "won" : c.IsDealt ? "" : "no";
                sb.Append($"<span class=\"{cls}\">{Card(c.HighCard, c.HighIsRed)}{Card(c.LowCard, c.LowIsRed)} {N(c.Dealt)}·{N(c.Won)}</span>");
            }
            sb.Append("</div></div>");
        }
        sb.Append("</div></div></body></html>");
        return sb.ToString();

        static string Card(string text, bool red) => red ? $"<span class=\"red\">{WebUtility.HtmlEncode(text)}</span>" : WebUtility.HtmlEncode(text);
    }
}
