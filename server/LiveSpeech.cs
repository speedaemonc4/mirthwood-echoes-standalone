using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// The socket never owns a social turn. A dropped connection can only retry synthesis.
internal static class LiveSpeech
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    const string Protocol = "echoes.speech.v1";
    internal static async Task Serve(HttpContext ctx, PocketSpeech speech, IHostApplicationLifetime app)
    {
        if (!ctx.WebSockets.IsWebSocketRequest || !ctx.WebSockets.WebSocketRequestedProtocols.Contains(Protocol))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        using var socket = await ctx.WebSockets.AcceptWebSocketAsync(Protocol);
        DialogueTimes.Connected();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.ApplicationStopping);
        using var registration = stop.Token.Register(socket.Abort);
        Task? current = null;
        var buffer = new byte[8192];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                int length = 0;
                WebSocketReceiveResult chunk;
                do
                {
                    if (length == buffer.Length) return;
                    chunk = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length-length), stop.Token);
                    if (chunk.MessageType != WebSocketMessageType.Text) return;
                    length += chunk.Count;
                } while (!chunk.EndOfMessage);
                // Read during synthesis so that disconnect/mute cancels generation immediately.
                // One line at a time per connection. Never enqueue an unbounded request stream.
                var request = JsonNode.Parse(buffer.AsSpan(0, length)) as JsonObject;
                if (request == null || !Guid.TryParseExact(request.S("id"), "N", out _)) return;
                if (current != null) await current;
                current = Send(socket, speech, request, stop.Token);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or JsonException or IOException) { }
        finally
        {
            stop.Cancel();
            if (current != null) await current;
        }
    }

    static async Task Send(WebSocket socket, PocketSpeech speech, JsonObject request, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            string id = request.S("id");
            int index = 0;
            var watch = Stopwatch.StartNew();
            await speech.Stream(request, async part =>
            {
                byte[] meta = JsonSerializer.SerializeToUtf8Bytes(new {
                    id, index, part.Voice, part.Narrated, part.Start, part.End, part.Cues, part.Timing
                }, Web);
                byte[] header = new byte[4+meta.Length];
                BinaryPrimitives.WriteInt32LittleEndian(header, meta.Length);
                meta.CopyTo(header, 4);
                await socket.SendAsync(header.AsMemory(), WebSocketMessageType.Binary, false, deadline.Token);
                await socket.SendAsync(part.Audio.AsMemory(), WebSocketMessageType.Binary, true, deadline.Token);
                if (index++ == 0) DialogueTimes.Audio(watch.ElapsedMilliseconds);
            }, deadline.Token);
            await socket.SendAsync(Encoding.UTF8.GetBytes(id).AsMemory(), WebSocketMessageType.Text, true, deadline.Token);
        }
        catch (Exception) { socket.Abort(); } // The game can still use the original HTTP route.
    }
}

// Only the most recent timings, never the prompt, words, actor or provider key.
internal static class DialogueTimes
{
    static long context = -1, firstDelta = -1, ready = -1, audio = -1, hits, connections;
    internal static void Prepared(long contextMs, long deltaMs, long readyMs)
    {
        Interlocked.Exchange(ref context, contextMs);
        Interlocked.Exchange(ref firstDelta, deltaMs);
        Interlocked.Exchange(ref ready, readyMs);
    }
    internal static void Audio(long ms) => Interlocked.Exchange(ref audio, ms);
    internal static void Hit() => Interlocked.Increment(ref hits);
    internal static void Connected() => Interlocked.Increment(ref connections);
    internal static object Snapshot() => new {
        contextMs=Interlocked.Read(ref context), providerFirstDeltaMs=Interlocked.Read(ref firstDelta),
        preparedMs=Interlocked.Read(ref ready), firstAudioSentMs=Interlocked.Read(ref audio),
        preparedClips=Interlocked.Read(ref hits), speechConnections=Interlocked.Read(ref connections)
    };
}

// A complete first sentence can be synthesized even before its JSON string ends.
// The speculative render has no permission to speak.
// The final, native-selected sentence and voice must match the prepared clip exactly.
internal sealed class OpeningAudio(PocketSpeech speech, JsonNode request, string field)
{
    readonly string voice = request.S("speechVoice");
    bool attempted;
    internal void Observe(StringBuilder wire, string delta, CancellationToken ct)
    {
        if (attempted || voice.Length == 0 || wire.Length > 4096 ||
            !delta.AsSpan().ContainsAny("\".!? ")) return;
        string text = wire.ToString();
        int start = text.IndexOf('{');
        if (start < 0) return;
        try
        {
            var bytes=Encoding.UTF8.GetBytes(text[start..]);
            var tokens = new Utf8JsonReader(bytes, false, default);
            while (tokens.Read())
            {
                if (tokens.CurrentDepth != 1 || tokens.TokenType != JsonTokenType.PropertyName ||
                    !tokens.ValueTextEquals(field)) continue;
                int valueStart=(int)tokens.BytesConsumed;
                if (!tokens.Read())
                {
                    var tail=bytes.AsSpan(valueStart).TrimStart((byte)' ');
                    if(tail.IsEmpty || tail[0]!='"')return;
                    for(int i=1;i<tail.Length-1;i++){
                        if((tail[i]!='.' && tail[i]!='!' && tail[i]!='?') || tail[i+1]!=' ')continue;
                        var sentence=tail[..(i+2)].ToArray();
                        sentence[^1]=(byte)'"';
                        if(JsonSerializer.Deserialize<string>(sentence) is {} first && !first.Contains('*')){
                            attempted=true;
                            speech.Prepare(voice,first,ct);
                        }
                        return;
                    }
                    return;
                }
                attempted = true;
                if (tokens.TokenType == JsonTokenType.String && tokens.GetString() is {Length: >0 and <=900} words)
                    speech.Prepare(voice, words, ct);
                return;
            }
        }
        catch (JsonException) { attempted = true; }
    }
}
