using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Mirthwood.Echoes
{
    // Network work stays off Unity's thread. Only ConversationSpeech can start a clip.
    internal sealed class LiveSpeech : IDisposable
    {
        const string Protocol = "echoes.speech.v1";
        static readonly SemaphoreSlim lane = new SemaphoreSlim(1);
        static ClientWebSocket shared;
        static Uri connected;
        static DateTime retryAfter;

        internal sealed class Clip
        {
            internal JObject Part;
            internal byte[] Wave;
        }
        readonly ConcurrentQueue<Clip> clips = new ConcurrentQueue<Clip>();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly string id = Guid.NewGuid().ToString("N");
        internal volatile bool Failed;
        internal volatile bool Done;
        internal bool Take(out Clip clip) => clips.TryDequeue(out clip);

        internal LiveSpeech(string address, string voice, string words)
        {
            var token = stop.Token;
            stop.CancelAfter(40000);
            Task.Run(() => Run(address,voice,words,token));
        }

        async Task Run(string address,string voice,string words,CancellationToken token)
        {
            bool held=false;
            try
            {
                var http=new Uri(address);
                if(http.Scheme!="http" || http.Host!="127.0.0.1" || http.AbsolutePath!="/api/voices/speech")
                    throw new InvalidOperationException();
                var uri=new Uri("ws://127.0.0.1:"+http.Port+"/api/voices/live");
                await lane.WaitAsync(token);
                held=true;
                if(DateTime.UtcNow<retryAfter) { Failed=true; return; }
                if(connected!=uri || shared?.State!=WebSocketState.Open)
                {
                    shared?.Dispose();
                    shared=new ClientWebSocket();
                    shared.Options.Proxy=null;
                    shared.Options.AddSubProtocol(Protocol);
                    using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        limit.CancelAfter(1000);
                        await shared.ConnectAsync(uri,limit.Token);
                    }
                    if(shared.SubProtocol!=Protocol)throw new InvalidDataException();
                    connected=uri;
                }
                var request=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new {id,voice,text=words}));
                await shared.SendAsync(new ArraySegment<byte>(request),WebSocketMessageType.Text,true,token);
                await Receive(shared,words.Length,token);
            }
            catch(Exception)
            {
                Failed=true;
                if(held)
                {
                    shared?.Dispose();
                    shared=null;
                    if(!token.IsCancellationRequested)retryAfter=DateTime.UtcNow.AddSeconds(10);
                }
            }
            finally
            {
                if(held)lane.Release();
                Done=true;
            }
        }

        async Task Receive(ClientWebSocket socket,int length,CancellationToken token)
        {
            byte[] scratch=new byte[32768];
            int index=0,total=0,last=0;
            using(var frame=new MemoryStream())
            {
                while(true)
                {
                    frame.SetLength(0);
                    WebSocketReceiveResult read;
                    do
                    {
                        read=await socket.ReceiveAsync(new ArraySegment<byte>(scratch),token);
                        total+=read.Count;
                        if(read.MessageType==WebSocketMessageType.Close || total>32*1024*1024)
                            throw new InvalidDataException();
                        frame.Write(scratch,0,read.Count);
                    } while(!read.EndOfMessage);
                    var bytes=frame.GetBuffer();
                    if(read.MessageType==WebSocketMessageType.Text)
                    {
                        if(Encoding.UTF8.GetString(bytes,0,(int)frame.Length)!=id)throw new InvalidDataException();
                        return;
                    }
                    if(frame.Length<48)throw new InvalidDataException();
                    int size=BitConverter.ToInt32(bytes,0);
                    if(size<1 || size>65536 || size>frame.Length-48)throw new InvalidDataException();
                    var meta=JObject.Parse(Encoding.UTF8.GetString(bytes,4,size));
                    if((string)meta["id"]!=id || (int)meta["index"]!=index++ ||
                        (int)meta["start"]<last || (int)meta["end"]>length ||
                        (int)meta["start"]>=(int)meta["end"] || !(meta["cues"] is JArray))
                        throw new InvalidDataException();
                    last=(int)meta["end"];
                    byte[] wave=new byte[(int)frame.Length-size-4];
                    Buffer.BlockCopy(bytes,4+size,wave,0,wave.Length);
                    clips.Enqueue(new Clip {Part=meta,Wave=wave});
                }
            }
        }

        public void Dispose()
        {
            if(!Done)stop.Cancel();
            stop.Dispose();
        }

        internal static void Shutdown()
        {
            if(!lane.Wait(0))return;
            try { shared?.Dispose(); shared=null; }
            finally { lane.Release(); }
        }
    }
}
