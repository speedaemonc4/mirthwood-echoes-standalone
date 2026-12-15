using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mirthwood.Echoes;

public sealed record WordCue(int Ms,int End);
public sealed record SpokenPart(string Voice,bool Narrated,int Start,int End,byte[] Audio,WordCue[] Cues,string Timing);

public sealed class PocketSpeech(VoiceCast cast) : IDisposable, IAsyncDisposable
{
    readonly SemaphoreSlim gate=new(1);
    readonly WordAlignment words=new();
#if ECHOES_STANDALONE
    readonly LocalSpeech local=new();
    public Task<bool> Available(CancellationToken ct) => local.Available(ct);
#else
    readonly HttpClient http=new(new SocketsHttpHandler {
        UseProxy=false, AllowAutoRedirect=false, ConnectTimeout=TimeSpan.FromSeconds(2)
    }) { BaseAddress=new Uri("http://127.0.0.1:8086/"), Timeout=TimeSpan.FromSeconds(30) };

    public async Task<bool> Available(CancellationToken ct)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(2));
        try{
            var data=await http.GetFromJsonAsync<JsonObject>("v1/models",limit.Token);
            return data?["data"] is JsonArray models && models.Any(m=>m?["id"]?.ToString()=="pocket-tts");
        }catch(HttpRequestException){return false;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return false;}
        catch(System.Text.Json.JsonException){return false;}
    }
#endif

    Task warmup=Task.CompletedTask;
    public Task Warm(CancellationToken ct) => warmup=Initialize(ct);

    async Task Initialize(CancellationToken ct)
    {
        try { if ((await cast.Settings()).Enabled) await Available(ct); }
        catch (Exception) { /* Optional warmup. Normal synthesis reports any failure. */ }
    }

    // At most one speculative clip, never a backlog of guessed branches.
    readonly object pendingLock = new();
    (string Voice,string Line,Task<SpokenPart?> Clip,long Until)? pending;
    // A clipped "Ah..." can sound like a squeak in isolation. Give the voice the
    // next words, keeping every caption and word cue at its original offset.
    static string SpeechPauses(string text) => Regex.Replace(text,
        @"\b(ah+|oh+|ooh+|uh+|um+|eh+|hm+|mm+|huh)(\.{3,}|…)(?=[ \t]*\p{L})",
        m=>m.Groups[1].Value + ",".PadRight(m.Groups[2].Length),
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal void Prepare(string voice,string text,CancellationToken ct)
    {
        text=SpeechPauses(text);
        var first=Sections(text).FirstOrDefault();
        if(voice.Length==0 || first.Action || first.End-first.Start is < 2 or > 180 || voice.Length>32 || ct.IsCancellationRequested)return;
        var line=text[first.Start..first.End];
        lock(pendingLock){
            if(gate.CurrentCount==0 || pending is {} old && !old.Clip.IsCompleted)return;
            pending=(voice,line,Task.Run(async () => {
                try{
                    if(!(await cast.Settings()).Enabled || !cast.Roster().Any(v=>v.Id==voice) ||
                        !await gate.WaitAsync(0,ct))return null;
                    try{return await Render(voice,line,0,false,ct);}
                    finally{gate.Release();}
                }catch(Exception){return null;}
            }),Environment.TickCount64+30000);
        }
    }

    public async Task<SpokenPart[]> Speak(JsonObject input,CancellationToken ct)
    {
        var parts=new List<SpokenPart>();
        await Stream(input,part=>{parts.Add(part);return Task.CompletedTask;},ct);
        return parts.ToArray();
    }

    internal async Task Stream(JsonObject input,Func<SpokenPart,Task> send,CancellationToken ct)
    {
        string voice=input.Required("voice",32), text=SpeechPauses(input.Required("text",1200));
        if(voice!="narrator"&&!cast.Roster().Any(v=>v.Id==voice))throw new UserError("Unknown cast voice.");
        if(!(await cast.Settings()).Enabled)throw new UserError("Voice playback is off.",409);
#if !ECHOES_STANDALONE
        try{
#endif
            foreach(var part in Sections(text)){
                ct.ThrowIfCancellationRequested();
                var line=text[part.Start..part.End];
                string selected=part.Action?"narrator":voice;
                Task<SpokenPart?>? prepared=null;
                lock(pendingLock){
                    if(pending is {} p && part.Start==0 && !part.Action && p.Until>Environment.TickCount64 &&
                        p.Voice==selected && p.Line==line){
                        prepared=p.Clip;
                        pending=null;
                    }
                }
                var clip=prepared==null?null:await prepared.WaitAsync(ct);
                if(clip==null){
                    await gate.WaitAsync(ct);
                    try{clip=await Render(selected,line,part.Start,part.Action,ct);}
                    finally{gate.Release();}
                }else DialogueTimes.Hit();
                await send(clip);
            }
#if !ECHOES_STANDALONE
        }
        catch(HttpRequestException){throw new UserError("Dwemer Pocket TTS is offline on port 8086.",503);}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){throw new UserError("Dwemer Pocket TTS took too long to respond.",503);}
#endif
    }

    async Task<SpokenPart> Render(string selected,string line,int start,bool action,CancellationToken ct)
    {
        var reference=cast.InstalledReference(selected);
#if ECHOES_STANDALONE
        var modified=File.GetLastWriteTimeUtc(reference);
        if(!voices.TryGetValue(reference,out var cached) || cached.Modified!=modified){
            cached=(modified,ReadSamples(await File.ReadAllBytesAsync(reference,ct)));
            if(voices.Count>=40)voices.Clear();
            voices[reference]=cached;
        }
        var prompt=cached.Samples;
        // Reuse exact short lines only in this server process. Access is serialized by gate.
        var key=(reference,modified,line);
        if(!shortClips.TryGetValue(key,out var wave)){
            wave=await local.Render(line,prompt,ct);
            if(line.Length<=32 && wave.Length<=144044){
                if(shortClips.Count>=48)shortClips.Remove(shortClips.Keys.First());
                shortClips[key]=wave;
            }
        }
#else
        // Dwemer audio.cpp requires a length-delimited request body.
        byte[] payload=JsonSerializer.SerializeToUtf8Bytes(new {
            model="pocket-tts", input=line, voice_ref=reference, response_format="wav"
        });
        using var body=new ByteArrayContent(payload);
        body.Headers.ContentType=new MediaTypeHeaderValue("application/json");
        using var reply=await http.PostAsync("v1/audio/speech",body,ct);
        if(!reply.IsSuccessStatusCode)throw new UserError($"Dwemer could not speak this line (HTTP {(int)reply.StatusCode}).",503);
        byte[] wave=await reply.Content.ReadAsByteArrayAsync(ct);
#endif
        var samples=ReadSamples(wave);
        var cues=words.Align(line,samples,start,Path.Combine(AppContext.BaseDirectory,"alignment"),out string timing);
        return new(selected,action,start,start+line.Length,wave,cues,timing);
    }
#if ECHOES_STANDALONE
    readonly Dictionary<string,(DateTime Modified,float[] Samples)> voices=new();
    readonly Dictionary<(string Reference,DateTime Modified,string Text),byte[]> shortClips=new();
#endif

    static float[] ReadSamples(byte[] wave)
    {
        bool pcm=false;
        if(wave.Length>=44 && wave.Length<=16_000_000 && wave.AsSpan(0,4).SequenceEqual("RIFF"u8) && wave.AsSpan(8,4).SequenceEqual("WAVE"u8)){
            for(int at=12;at+8<=wave.Length;){
                var tag=wave.AsSpan(at,4); int size=BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(at+4,4));
                if(size<0||size>wave.Length-at-8)break;
                var body=wave.AsSpan(at+8,size);
                if(tag.SequenceEqual("fmt "u8)&&size>=16)pcm=BinaryPrimitives.ReadUInt16LittleEndian(body)==1&&
                    BinaryPrimitives.ReadUInt16LittleEndian(body[2..])==1&&BinaryPrimitives.ReadInt32LittleEndian(body[4..])==24000&&
                    BinaryPrimitives.ReadUInt16LittleEndian(body[14..])==16;
                if(tag.SequenceEqual("data"u8)&&pcm&&size>=2&&size%2==0){
                    var samples=new float[size/2];
                    for(int i=0;i<samples.Length;i++)samples[i]=BinaryPrimitives.ReadInt16LittleEndian(body[(i*2)..])/32768f;
                    return samples;
                }
                at+=8+size+(size&1);
            }
        }
        throw new UserError("Pocket TTS received an unreadable speech recording.",502);
    }

    static List<(int Start,int End,bool Action)> Sections(string text)
    {
        var sections=new List<(int,int,bool)>();
        void Add(int start,int end,bool action){
            if(start>=end)return;
            foreach(Match m in Regex.Matches(text[start..end],@"[^.!?\r\n]+[.!?]*")){
                int a=start+m.Index,b=a+m.Length;
                while(a<b&&char.IsWhiteSpace(text[a]))a++;
                while(b>a&&char.IsWhiteSpace(text[b-1]))b--;
                if(a<b&&text[a..b].Any(char.IsLetterOrDigit))sections.Add((a,b,action));
            }
        }
        int at=0;
        foreach(var span in ActionNotation.Find(text)){
            Add(at,span.Open,false);Add(span.Open+1,span.End,true);at=span.End+1;
        }
        Add(at,text.Length,false);return sections;
    }
    public async ValueTask DisposeAsync()
    {
        await warmup;
        Task? last;
        lock(pendingLock)last=pending?.Clip;
        if(last!=null)await last;
        Dispose();
    }

    public void Dispose()
    {
#if ECHOES_STANDALONE
        local.Dispose();
#else
        http.Dispose();
#endif
        words.Dispose();
        gate.Dispose();
    }
}
