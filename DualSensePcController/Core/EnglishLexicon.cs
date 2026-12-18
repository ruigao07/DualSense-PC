namespace DualSensePcController.Core;

public readonly record struct CompletionOptions(bool English, bool OtherLanguages, bool Voice);

public static class EnglishLexicon
{
    public static IReadOnlyList<string> Words { get; } = Load();

    public static IReadOnlyList<string> Suggest(string prefix, CompletionOptions options, int limit = 8)
    {
        if (!options.English || string.IsNullOrEmpty(prefix) || limit <= 0)
            return Array.Empty<string>();
        var list = new List<string>(limit);
        foreach (var word in Words)
        {
            if (!word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            list.Add(MatchCase(prefix, word));
            if (list.Count == limit)
                break;
        }

        return list;
    }

    public static string MatchCase(string prefix, string word)
    {
        if (prefix.Length == 0 || !char.IsUpper(prefix[0]))
            return word;
        if (prefix.Length > 1 && prefix.All(char.IsUpper))
            return word.ToUpperInvariant();
        return char.ToUpperInvariant(word[0]) + word[1..];
    }

    static IReadOnlyList<string> Load()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<string>();
        foreach (var part in Raw.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = part.Trim().ToLowerInvariant();
            if (word.Length < 2 || !seen.Add(word))
                continue;
            list.Add(word);
        }

        return list;
    }

    const string Raw = """
        the of and to in is it you that he was for on are with as his they be at one have this from or had by not but what all were we when your can said there use an each which she do how their if will up other about out many then them these so some her would make like him into time has look two more write go see number no way could people my than first water been call who its now find long down day did get come made may part over new sound take only little work know place year live me back give most very after thing our just name good sentence man think say great where help through much before line right too mean old any same tell boy follow came want show also around form three small set put end does another well large must big even such because turn here why ask went men read need land different home us move try kind hand picture again change off play spell air away animal house point page letter mother answer found study still learn should world high every near add food between own below country plant last school father keep tree never start city earth eye light thought head under story saw left dont few while along might close something seem next hard open example begin life always those both paper together got group often run important until children side feet car mile night walk white sea began grow took river four carry state once book hear stop without second later miss idea enough eat face watch far real almost let above girl sometimes mountain cut young talk soon list song being leave family body music color stand sun question fish area mark dog horse birds problem complete room knew since ever piece told usually friends easy heard order red door sure become top ship across today during short better best however low hours black products happened whole measure remember early waves reached listen wind rock space covered fast several hold himself toward five step morning passed true hundred against pattern table north slowly money map farm pulled draw voice seen cold cried plan notice south sing war ground fall king town I'll yes okay hello thanks please sorry window file save search message email computer keyboard mouse screen button click type text phone address tomorrow maybe really someone everyone anyone always never still already another before after again where when which while would could should about above under into from with this that these those them then than there their they think thing something anything nothing share copy create start stop close open new old send help work school friend family water food time good great right left next back today name
        """;
}
