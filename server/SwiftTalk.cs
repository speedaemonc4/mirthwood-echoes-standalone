using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

public sealed partial class Conversation
{
    // Only this field may be heard before Mirthwood picks the branch. Never stream
    // a guess from a warm/neutral/cool alternative, card, gesture or farewell.
    const string SwiftFormat = """
        Return one compact JSON object. Start with "say", a short complete spoken answer that fits EVERY reaction, even if you must leave. Put it first. Answer directly in character. A greeting can be two words. No question, directions, labels, promises or farewell in this first sentence. Use "" when no shared opening fits.
        Next write "topic" for the player's words (Small Talk for greetings or unclear speech), then "flow". Optional warm, neutral and cool strings add DIFFERENT short words after say according to mood. Never repeat say. If say is empty supply all three full replies. Keep new promises consistent and in the scored answers. For leave include goodbye in each tail. For a question avoid asking another when ending. A single optional "farewell" may serve all reactions. For invitation cards write only the part after say.
        Include commitments and learned as instructed. Omit empty optional tails and cards. No Markdown.
        """;

    static string? SharedSentence(string text,string name)
    {
        text=text.Trim();
        if(text.Length is <2 or >160 || text[^1] is not ('.' or '!') ||
            text[..^1].IndexOfAny(['.','!','?','*','<','>','{','}','[',']','"',':'])>=0 ||
            // TalkEndings keeps "Good day." in continuing answers too.
            text.Any(char.IsControl) || !text.Any(char.IsLetter) ||
            (TalkEndings.IsParting(text) && !text.Equals("Good day.",StringComparison.OrdinalIgnoreCase)) ||
            CharacterLine(text,name)!=text)return null;
        return text;
    }

    // A model can wrap the object in prose or fences, or return just the
    // comma-separated properties. Accept only one object. Do not speak wrappers.
    static string SwiftEnvelope(string text,bool complete)
    {
        text=text.Trim().TrimStart('\uFEFF').TrimStart();
        int start=text.IndexOf('{');
        if(text.StartsWith("\"say\"",StringComparison.Ordinal)){
            text="{"+text+(complete?"}":"");
            start=0;
        }
        if(start<0 || start>256 || text.AsSpan(0,start).IndexOfAny('[','}',']')>=0)return "";
        int end=complete?text.LastIndexOf('}')+1:text.Length;
        return end>start?text[start..end]:"";
    }

    static JsonObject SwiftPacket(string text)
    {
        var envelope=SwiftEnvelope(text,true);
        if(envelope.Length>0){
            try{
                if(JsonNode.Parse(envelope,documentOptions:new JsonDocumentOptions{AllowTrailingCommas=true}) is JsonObject packet)
                    return packet;
            }catch(JsonException){ /* Do not guess incomplete words or score a broken packet. */ }
        }
        throw new UserError("Swift did not finish a readable Talk reply.",502);
    }

    static string? ReadOpening(StringBuilder wire,string name)
    {
        if(wire.Length>1024)return null;
        try{
            var envelope=SwiftEnvelope(wire.ToString(),false);
            if(envelope.Length==0)return null;
            var reader=new Utf8JsonReader(Encoding.UTF8.GetBytes(envelope),false,default);
            // Field order may vary. An alternative or nested card is never a common line.
            while(reader.Read()){
                if(reader.CurrentDepth!=1 || reader.TokenType!=JsonTokenType.PropertyName ||
                    !reader.ValueTextEquals("say"))continue;
                if(reader.Read() && reader.TokenType==JsonTokenType.String)
                    return SharedSentence(reader.GetString()!,name);
                break;
            }
        }catch(JsonException){ /* The complete envelope is validated by PrepareTalk. */ }
        return null;
    }

    // Once announced, the opening belongs to this turn. Without a complete
    // decision it is unscored, with no invented cards, commitments or memories.
    static JsonObject OpeningReceipt(string line) => new(){
        ["openingOnly"]=true,["provider"]="ploofy",["model"]="swift",["topic"]="None",
        ["choices"]=new JsonObject{["neutral"]=line,["warm"]=line,["cool"]=line}
    };

    static string JoinOpening(string lead,string tail)
    {
        tail=tail.Trim();
        return tail.Length==0?lead:lead.Length==0||tail==lead||tail.StartsWith(lead+" ",StringComparison.Ordinal)
            ?tail:lead+" "+tail;
    }

    static string ExpandSwift(JsonObject packet,string? sent,string name)
    {
        string lead=packet["say"] is JsonValue v && v.TryGetValue<string>(out var words)?words.Trim():"";
        if(sent!=null && sent!=lead)throw new UserError("The reply changed while speaking.",502);
        if(lead.Length>900)throw new UserError("The Talk reply was too long.",502);
        foreach(string key in new[]{"neutral","warm","cool"}){
            if(lead.Length!=0){
                string tail=packet[key] is JsonValue t && t.TryGetValue<string>(out var extra)?extra:"";
                packet[key]=JoinOpening(lead,tail);
            }
        }
        if(packet["farewells"]==null && packet["farewell"] is JsonValue parting && parting.TryGetValue<string>(out var phrase))
            packet["farewells"]=new JsonObject{["warm"]=phrase,["neutral"]=phrase,["cool"]=phrase};
        return SharedSentence(lead,name)??"";
    }
}
