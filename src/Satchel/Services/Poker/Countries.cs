namespace Satchel.Services.Poker;

/// <summary>Country names as poker sites write them, with a two-letter code (for chips) and a region (for the region table).</summary>
public static class Countries
{
    private const string Data =
        "Afghanistan|AF|Asia;Albania|AL|Europe;Algeria|DZ|Africa;Andorra|AD|Europe;Angola|AO|Africa;Antigua and Barbuda|AG|North America;" +
        "Argentina|AR|South America;Armenia|AM|Asia;Aruba|AW|North America;Australia|AU|Oceania;Austria|AT|Europe;Azerbaijan|AZ|Asia;" +
        "Bahamas|BS|North America;Bahrain|BH|Asia;Bangladesh|BD|Asia;Barbados|BB|North America;Belarus|BY|Europe;Belgium|BE|Europe;" +
        "Belize|BZ|North America;Benin|BJ|Africa;Bermuda|BM|North America;Bhutan|BT|Asia;Bolivia|BO|South America;" +
        "Bosnia and Herzegovina|BA|Europe;Bosnia & Herzegovina|BA|Europe;Botswana|BW|Africa;Brazil|BR|South America;Brunei|BN|Asia;" +
        "Brunei Darussalam|BN|Asia;Bulgaria|BG|Europe;Burkina Faso|BF|Africa;Cambodia|KH|Asia;Cameroon|CM|Africa;Canada|CA|North America;" +
        "Cape Verde|CV|Africa;Cayman Islands|KY|North America;Chile|CL|South America;China|CN|Asia;Colombia|CO|South America;" +
        "Costa Rica|CR|North America;Croatia|HR|Europe;Cuba|CU|North America;Curacao|CW|North America;Curaçao|CW|North America;Cyprus|CY|Europe;" +
        "Czech Republic|CZ|Europe;Czechia|CZ|Europe;Denmark|DK|Europe;Dominica|DM|North America;Dominican Republic|DO|North America;" +
        "Ecuador|EC|South America;Egypt|EG|Africa;El Salvador|SV|North America;Estonia|EE|Europe;Ethiopia|ET|Africa;Faroe Islands|FO|Europe;" +
        "Fiji|FJ|Oceania;Finland|FI|Europe;France|FR|Europe;French Guiana|GF|South America;Gabon|GA|Africa;Georgia|GE|Asia;Germany|DE|Europe;" +
        "Ghana|GH|Africa;Gibraltar|GI|Europe;Greece|GR|Europe;Greenland|GL|North America;Grenada|GD|North America;Guadeloupe|GP|North America;" +
        "Guatemala|GT|North America;Guernsey|GG|Europe;Guyana|GY|South America;Haiti|HT|North America;Honduras|HN|North America;" +
        "Hong Kong|HK|Asia;Hungary|HU|Europe;Iceland|IS|Europe;India|IN|Asia;Indonesia|ID|Asia;Iran|IR|Asia;Iraq|IQ|Asia;Ireland|IE|Europe;" +
        "Isle of Man|IM|Europe;Israel|IL|Asia;Italy|IT|Europe;Ivory Coast|CI|Africa;Cote d'Ivoire|CI|Africa;Jamaica|JM|North America;" +
        "Japan|JP|Asia;Jersey|JE|Europe;Jordan|JO|Asia;Kazakhstan|KZ|Asia;Kenya|KE|Africa;Korea|KR|Asia;South Korea|KR|Asia;" +
        "Korea, Republic of|KR|Asia;Kosovo|XK|Europe;Kuwait|KW|Asia;Kyrgyzstan|KG|Asia;Laos|LA|Asia;Latvia|LV|Europe;Lebanon|LB|Asia;" +
        "Liechtenstein|LI|Europe;Lithuania|LT|Europe;Luxembourg|LU|Europe;Macao|MO|Asia;Macau|MO|Asia;Macedonia|MK|Europe;" +
        "North Macedonia|MK|Europe;Madagascar|MG|Africa;Malawi|MW|Africa;Malaysia|MY|Asia;Maldives|MV|Asia;Mali|ML|Africa;Malta|MT|Europe;" +
        "Martinique|MQ|North America;Mauritius|MU|Africa;Mexico|MX|North America;Moldova|MD|Europe;Moldova, Republic of|MD|Europe;" +
        "Monaco|MC|Europe;Mongolia|MN|Asia;Montenegro|ME|Europe;Morocco|MA|Africa;Mozambique|MZ|Africa;Myanmar|MM|Asia;Namibia|NA|Africa;" +
        "Nepal|NP|Asia;Netherlands|NL|Europe;Netherlands Antilles|AN|North America;New Caledonia|NC|Oceania;New Zealand|NZ|Oceania;" +
        "Nicaragua|NI|North America;Niger|NE|Africa;Nigeria|NG|Africa;Norway|NO|Europe;Oman|OM|Asia;Pakistan|PK|Asia;Palestine|PS|Asia;" +
        "Panama|PA|North America;Papua New Guinea|PG|Oceania;Paraguay|PY|South America;Peru|PE|South America;Philippines|PH|Asia;" +
        "Poland|PL|Europe;Portugal|PT|Europe;Puerto Rico|PR|North America;Qatar|QA|Asia;Reunion|RE|Africa;Réunion|RE|Africa;Romania|RO|Europe;" +
        "Russia|RU|Europe;Russian Federation|RU|Europe;Rwanda|RW|Africa;Saint Lucia|LC|North America;San Marino|SM|Europe;" +
        "Saudi Arabia|SA|Asia;Senegal|SN|Africa;Serbia|RS|Europe;Seychelles|SC|Africa;Sierra Leone|SL|Africa;Singapore|SG|Asia;" +
        "Slovakia|SK|Europe;Slovenia|SI|Europe;South Africa|ZA|Africa;Spain|ES|Europe;Sri Lanka|LK|Asia;Suriname|SR|South America;" +
        "Sweden|SE|Europe;Switzerland|CH|Europe;Taiwan|TW|Asia;Tajikistan|TJ|Asia;Tanzania|TZ|Africa;Thailand|TH|Asia;Togo|TG|Africa;" +
        "Trinidad and Tobago|TT|North America;Tunisia|TN|Africa;Turkey|TR|Asia;Türkiye|TR|Asia;Turkmenistan|TM|Asia;Uganda|UG|Africa;" +
        "Ukraine|UA|Europe;United Arab Emirates|AE|Asia;United Kingdom|GB|Europe;Great Britain|GB|Europe;United States|US|North America;" +
        "USA|US|North America;United States of America|US|North America;Uruguay|UY|South America;Uzbekistan|UZ|Asia;Venezuela|VE|South America;" +
        "Vietnam|VN|Asia;Viet Nam|VN|Asia;Virgin Islands|VI|North America;Yemen|YE|Asia;Zambia|ZM|Africa;Zimbabwe|ZW|Africa";

    private static readonly Dictionary<string, (string Code, string Region)> Map = Build();

    private static Dictionary<string, (string, string)> Build()
    {
        var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Data.Split(';'))
        {
            var parts = entry.Split('|');
            if (parts.Length == 3) map.TryAdd(parts[0], (parts[1], parts[2]));
        }
        return map;
    }

    /// <summary>"BG" for "Bulgaria"; for a name not in the list, its first two letters; "" for none.</summary>
    public static string Code(string country)
    {
        if (string.IsNullOrWhiteSpace(country)) return "";
        if (Map.TryGetValue(country.Trim(), out var c)) return c.Code;
        var letters = new string(country.Where(char.IsLetter).Take(2).ToArray());
        return letters.ToUpperInvariant();
    }

    /// <summary>"Europe", "South America"…; "Other" for a name not in the list, "Not given" for none.</summary>
    public static string Region(string country)
    {
        if (string.IsNullOrWhiteSpace(country)) return "Not given";
        return Map.TryGetValue(country.Trim(), out var c) ? c.Region : "Other";
    }
}
