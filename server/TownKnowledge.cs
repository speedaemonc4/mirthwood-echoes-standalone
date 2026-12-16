using System.Text.Json.Nodes;
using Mirthwood.Echoes;

internal static class TownKnowledge
{
    internal static string? Home(JsonObject saved)
    {
        string id=saved.S("nativeId");
        if(saved.S("kind")!="NPC" || saved["unconfirmed"] is not JsonArray excluded || excluded.Any(x=>x?.ToString()==id) ||
            saved["raw"]?["controller"] is not JsonObject || string.IsNullOrWhiteSpace(saved.S("owner")) ||
            !WorkRoster.Shifts.Any(s=>s.ResidentId==id && s.Name==saved.S("name").Trim()))return null;
        var town=WorkRoster.Town(id);
        return town!=null && History(town)!=null?town:null;
    }

    internal static string? History(string town)=>town switch {
        "Brightoak"=>"Even when Brightoak was young, rich and poor depended on each other despite old divisions. People meet at the Hazy Hag. Medville once sent mead from the northern meadows.",
        "Ashmire"=>"Travellers described wooden homes and half-sunken houses in the iron-rich marsh around Ashmire. Wolf reckoned nobody was happier than the people here.",
        "Crossroads"=>"Bramble guessed Crossroads grew up to serve the limestone quarry at Barren Rock on the dry Lonely Plains. Its founding is uncertain.",
        "Greyshore"=>"Joan recalls envoys and trading ships coming to Greyshore from the Continent. Sailors looked to the island lighthouse to find harbour.",
        "Morwen Plains"=>"Morwen keeps a house on the Lonely Plains and sells herbs and elixirs when she has some to spare. Morwen Plains is a locality, not a town name.",
        "Thieves' End"=>"Trea says she and her friends call their shelter Thieves' End. They value its privacy. Do not disclose its whereabouts.",
        _=>null
    };

    static string Stamp(int minute)=>$"{minute/60:00}:{minute%60:00}";
    static string Range(int start,int end)=>Stamp(start)+"–"+Stamp(end);

    // Validate a complete board, regardless of shop order. Only compiled labels reach the prompt.
    internal static JsonArray? Posted(string town,int day,JsonObject board,JsonArray excluded)
    {
        if(day<0 || town=="" || board.S("town")!=town || board["shops"] is not JsonArray {Count:>0 and <=7} shops)return null;
        var registers=WorkRoster.Shifts.Where(s=>s.Serves && s.Town==town && WorkRoster.Scheduled(s,day))
            .GroupBy(s=>s.RegisterId).ToArray();
        if(shops.Count!=registers.Length)return null;
        var result=new JsonArray();
        foreach(var register in registers){
            var shop=shops.OfType<JsonObject>().FirstOrDefault(s=>s.S("id")==register.Key);
            var shifts=register.OrderBy(s=>s.Start).ToArray();
            if(shop?["shifts"] is not JsonArray rows || rows.Count!=shifts.Length ||
                shop.S("name")!=shifts[0].Workplace)return null;
            var staff=new JsonArray();
            int start=shifts[0].Start,end=shifts[0].End;
            for(int i=0;i<shifts.Length;i++){
                var shift=shifts[i];
                if(rows[i] is not JsonObject row || shift.Start>end ||
                    row["start"] is not JsonValue begin || !begin.TryGetValue<int>(out int a) || a!=shift.Start ||
                    row["end"] is not JsonValue until || !until.TryGetValue<int>(out int b) || b!=shift.End)return null;
                end=Math.Max(end,shift.End);
                bool confirmed=row.S("name")==shift.Name && !excluded.Any(x=>x?.ToString()==shift.ResidentId);
                string name=confirmed?shift.Name:"unknown";
                staff.Add($"{name} {Range(shift.Start,shift.End)}");
            }
            string hours=Range(start,end);
            if(shop.S("hours")!=hours)return null;
            result.Add(new JsonObject{["shop"]=shifts[0].Workplace,["hours"]=hours,["scheduledStaff"]=staff});
        }
        return result;
    }
}
