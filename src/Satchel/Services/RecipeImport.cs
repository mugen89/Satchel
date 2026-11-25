using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// Reads a recipe from a web page. Almost every recipe site describes its recipe for search engines in a schema.org
/// "Recipe" block (JSON-LD): name, picture, servings, times, ingredients and steps — that's what's read, no scraping of
/// the page layout. Pages without one still give their title, description and picture.
/// </summary>
public static partial class RecipeImport
{
    [GeneratedRegex(@"<script[^>]+type\s*=\s*[""']application/ld\+json[""'][^>]*>([\s\S]*?)</script>", RegexOptions.IgnoreCase)]
    private static partial Regex LdJson();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tags();

    public static async Task<Recipe?> FromUrlAsync(WebService web, string url, CancellationToken ct = default)
    {
        var html = await web.GetStringAsync(url, ct);
        if (html == null) return null;
        var (recipe, image) = Parse(html, url);
        if (recipe == null) return null;
        // The picture, made small for the book.
        if (image != null)
        {
            var bytes = await web.GetBytesAsync(image, ct: ct);
            if (bytes != null)
            {
                try
                {
                    recipe.Photo = ImageService.Resize(bytes, 1600, photo: true);
                    recipe.Thumb = ImageService.Resize(bytes, 480, photo: true);
                }
                catch { /* not a picture we can read */ }
            }
        }
        return recipe;
    }

    /// <summary>The recipe on a page (null when the page has nothing usable).</summary>
    public static Recipe? FromHtml(string html, string url) => Parse(html, url).Recipe;

    /// <summary>The recipe on a page and the address of its picture.</summary>
    public static (Recipe? Recipe, string? Image) Parse(string html, string url)
    {
        foreach (Match m in LdJson().Matches(html))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(WebUtility.HtmlDecode(m.Groups[1].Value.Trim()).Trim().TrimEnd(';'), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
            catch (JsonException) { continue; }
            using (doc)
            {
                if (FindRecipe(doc.RootElement) is { } node) return (Read(node, url), Image(node, url));
            }
        }
        // No recipe block: the page's title and description at least.
        var preview = OpenGraph(html);
        if (preview.Title.Length == 0) return (null, null);
        return (new Recipe { Title = preview.Title, Description = preview.Description, SourceUrl = url }, preview.Image);
    }

    private static JsonElement? FindRecipe(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                    if (FindRecipe(item) is { } found) return found;
                break;
            case JsonValueKind.Object:
                if (IsRecipe(e)) return e;
                if (e.TryGetProperty("@graph", out var graph) && FindRecipe(graph) is { } g) return g;
                if (e.TryGetProperty("mainEntity", out var main) && FindRecipe(main) is { } me) return me;
                break;
        }
        return null;
    }

    private static bool IsRecipe(JsonElement e)
    {
        if (!e.TryGetProperty("@type", out var t)) return false;
        if (t.ValueKind == JsonValueKind.String) return t.GetString() == "Recipe";
        if (t.ValueKind == JsonValueKind.Array) return t.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "Recipe");
        return false;
    }

    private static Recipe Read(JsonElement r, string url)
    {
        var recipe = new Recipe
        {
            Title = Clean(Str(r, "name")),
            Description = Clean(Str(r, "description")),
            SourceUrl = url,
            Servings = Servings(r),
            PrepMinutes = RecipeMath.IsoMinutes(Str(r, "prepTime")),
            CookMinutes = RecipeMath.IsoMinutes(Str(r, "cookTime")),
            Cuisine = string.Join(", ", Strings(r, "recipeCuisine").Take(2)),
            Course = string.Join(", ", Strings(r, "recipeCategory").Take(2)),
            Author = Author(r),
        };
        if (recipe.PrepMinutes + recipe.CookMinutes == 0) recipe.CookMinutes = RecipeMath.IsoMinutes(Str(r, "totalTime"));
        var keywords = Strings(r, "keywords").SelectMany(k => k.Split(',')).Select(k => k.Trim()).Where(k => k.Length is > 0 and < 30).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(6);
        recipe.Tags = string.Join(", ", keywords);
        recipe.Ingredients = string.Join("\n", Strings(r, "recipeIngredient").Concat(Strings(r, "ingredients")).Select(s => Clean(s)).Where(s => s.Length > 0));
        recipe.Steps = Instructions(r);
        return recipe;
    }

    private static int Servings(JsonElement r)
    {
        if (!r.TryGetProperty("recipeYield", out var y)) return 4;
        IEnumerable<string> values = y.ValueKind switch
        {
            JsonValueKind.Array => y.EnumerateArray().Select(v => v.ToString()),
            _ => [y.ToString()]
        };
        foreach (var v in values)
        {
            var m = Regex.Match(v, @"\d+");
            if (m.Success && int.TryParse(m.Value, out var n) && n is > 0 and < 200) return n;
        }
        return 4;
    }

    private static string Author(JsonElement r)
    {
        if (!r.TryGetProperty("author", out var a)) return "";
        if (a.ValueKind == JsonValueKind.String) return Clean(a.GetString() ?? "");
        if (a.ValueKind == JsonValueKind.Object) return Clean(Str(a, "name"));
        if (a.ValueKind == JsonValueKind.Array) return string.Join(", ", a.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object ? Str(x, "name") : x.ToString()).Where(s => s.Length > 0).Take(2));
        return "";
    }

    /// <summary>Steps as lines; sections ("For the sauce") as "## …" headings.</summary>
    private static string Instructions(JsonElement r)
    {
        if (!r.TryGetProperty("recipeInstructions", out var ins)) return "";
        var sb = new StringBuilder();
        void Walk(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String:
                    foreach (var line in Clean(e.GetString() ?? "", keepLines: true).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)) sb.Append(line).Append('\n');
                    break;
                case JsonValueKind.Array:
                    foreach (var x in e.EnumerateArray()) Walk(x);
                    break;
                case JsonValueKind.Object:
                    var type = e.TryGetProperty("@type", out var t) ? t.ToString() : "";
                    if (type.Contains("HowToSection"))
                    {
                        var name = Clean(Str(e, "name"));
                        if (name.Length > 0) sb.Append("## ").Append(name).Append('\n');
                        if (e.TryGetProperty("itemListElement", out var items)) Walk(items);
                    }
                    else
                    {
                        var text = Clean(Str(e, "text"));
                        if (text.Length == 0) text = Clean(Str(e, "name"));
                        if (text.Length > 0) sb.Append(text).Append('\n');
                        else if (e.TryGetProperty("itemListElement", out var items)) Walk(items);
                    }
                    break;
            }
        }
        Walk(ins);
        return sb.ToString().TrimEnd();
    }

    private static string? Image(JsonElement r, string url)
    {
        if (!r.TryGetProperty("image", out var img)) return null;
        string? first = img.ValueKind switch
        {
            JsonValueKind.String => img.GetString(),
            JsonValueKind.Array => img.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object ? Str(x, "url") : x.ToString()).FirstOrDefault(s => s.Length > 0),
            JsonValueKind.Object => Str(img, "url"),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(first)) return null;
        return Uri.TryCreate(new Uri(url), first, out var abs) ? abs.ToString() : first;
    }

    private static IEnumerable<string> Strings(JsonElement r, string name)
    {
        if (!r.TryGetProperty(name, out var v)) yield break;
        if (v.ValueKind == JsonValueKind.String) { yield return v.GetString() ?? ""; yield break; }
        if (v.ValueKind == JsonValueKind.Array)
            foreach (var x in v.EnumerateArray())
                if (x.ValueKind == JsonValueKind.String) yield return x.GetString() ?? "";
                else if (x.ValueKind == JsonValueKind.Object) yield return Str(x, "name");
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind is JsonValueKind.Number ? v.ToString() : "") : "";

    private static string Clean(string s, bool keepLines = false)
    {
        s = WebUtility.HtmlDecode(WebUtility.HtmlDecode(s));
        if (keepLines) s = Regex.Replace(s, @"<\s*(br|/p|/li)\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Tags().Replace(s, " ");
        s = keepLines ? Regex.Replace(s, @"[ \t ]+", " ") : Regex.Replace(s, @"\s+", " ");
        return s.Trim();
    }

    private static (string Title, string Description, string? Image) OpenGraph(string html)
    {
        string? Meta(string name)
        {
            var m = Regex.Match(html, $@"<meta[^>]+(?:property|name)\s*=\s*[""']{Regex.Escape(name)}[""'][^>]*content\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, $@"<meta[^>]+content\s*=\s*[""']([^""']*)[""'][^>]*(?:property|name)\s*=\s*[""']{Regex.Escape(name)}[""']", RegexOptions.IgnoreCase);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
        }
        var title = Meta("og:title") ?? Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline).Groups[1].Value.Trim();
        return (WebUtility.HtmlDecode(title ?? ""), Meta("og:description") ?? Meta("description") ?? "", Meta("og:image"));
    }
}
