using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FMOD;
using FMODUnity;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using _Mirthwood.Scripts.Demo.Combat;

namespace Mirthwood.Echoes
{
    // The text and the native turn can finish independently of the audio service.
    internal sealed class ConversationSpeech
    {
        sealed class Line
        {
            public string Key, Text, Voice;
            public int Pitch;
            public readonly int Frame=Time.frameCount;
            public ConversationSpeech Owner;
            public Transform Anchor;
            public Func<bool> Visible;
            public IEnumerator Steps;
            public bool Playing;
            public UnityWebRequest Request;
            public LiveSpeech Stream;

            public bool Eligible()
            {
                if (!Owner.voicesEnabled()) return false;
                if (Playing) return true;
                if (!ReferenceEquals(Anchor,null) && (!Anchor || !Anchor.gameObject.activeInHierarchy)) return false;
                return Visible == null || Visible();
            }
            public bool ShowPlaceholder;
            public Action<string,bool> Draw;
        }
        // Keep insertion order for equal distances. The plugin advances one iterator per frame.
        // A synthesized line can wait at its first clip without losing its response or place.
        static readonly List<Line> queue = new List<Line>();
        static Line active;
        internal static bool Pending => queue.Count != 0;
        // The last spoken line can outlive its resident session or its native board.
        static float finishedAt = float.NegativeInfinity;
        static bool BetweenSpeakers => Time.unscaledTime - finishedAt < .48f;
        internal static bool WaitingForSpeech => Pending || BetweenSpeakers;
        readonly string speechAddress;
        readonly Func<bool> voicesEnabled;
        readonly Dictionary<string,string> offered = new Dictionary<string,string>();
        Sound sound;
        Channel channel;
        internal bool Busy => queue.Exists(line => line.Owner == this);
        internal Action<JObject> Witness;
        internal string LastError {get;private set;}

        internal ConversationSpeech(Plugin host,string speechAddress="http://127.0.0.1:17841/api/voices/speech",Func<bool> voicesEnabled=null)
        {
            this.speechAddress = speechAddress;
            this.voicesEnabled = voicesEnabled ?? (() => Plugin.Voices?.Enabled == true);
        }

        static string measuring;
        static float started;
        static int captionMs=-1,playMs=-1,queueMs=-1;
        static string transport;
        internal static object Timings => new {captionMs,playMs,queueMs,transport};
        internal static void BeginTalk(string id)
        {
            measuring=id;
            started=Time.realtimeSinceStartup;
            captionMs=playMs=queueMs=-1;
        }

        static int Elapsed() => (int)((Time.realtimeSinceStartup-started)*1000);
        internal static void Caption(string id)
        {
            if(id==measuring && captionMs<0)captionMs=Elapsed();
        }

        internal static string PreviewVoice(Character speaker)
        {
            var cast=Plugin.Voices;
            if(cast?.Enabled!=true)return null;
            try{return cast.Profile(speaker);}
            catch(Exception){return null;}
        }

        internal void Say(string key, Character speaker, string text, Action<string,bool> draw,bool showPlaceholder=true)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (offered.TryGetValue(key,out string previous))
            {
                if (text==previous) return;
                offered[key]=text;
                // A recovered final receipt owns the text. Update an unsaid line in place.
                var pending=queue.Find(line=>line.Owner==this && line.Key==key);
                if(pending!=null && pending.Steps==null){
                    pending.Stream?.Dispose();
                    pending.Stream=null;
                    pending.Text=text;pending.Draw=draw;return;
                }
                if(pending!=null)Remove(pending,false);
                draw?.Invoke(text,false);return;
            }
            offered.Add(key,text);
            var cast = Plugin.Voices;
            if (cast == null || !voicesEnabled() || (IsolatedGameRun.Active != null && Witness == null))
            {
                if(Busy)Stop(true);
                draw?.Invoke(text,false); return;
            }
            string voice = cast.Select(speaker,out int pitch);
            if (voice == null) { draw?.Invoke(text,false); return; }
            // Echoes owns captions when a native display mirrors the same utterance.
            var mirror=queue.Find(line=>line.Visible!=null && line.Anchor==speaker.transform && line.Text==text);
            if(mirror!=null)
            {
                if(mirror.Playing){draw?.Invoke(text,false);return;}
                Remove(mirror,false);
            }
            queue.Add(new Line { Owner=this, Anchor=speaker.transform, Key=key, Text=text, Voice=voice,
                Pitch=pitch, Draw=draw, ShowPlaceholder=showPlaceholder });
        }

        internal void OfferNative(Character speaker,string text,Func<bool> visible,Transform anchor)
        {
            if(speaker && queue.Exists(line=>line.Visible==null && line.Anchor==speaker.transform && line.Text==text))return;
            int pitch=0;
            string voice=speaker ? Plugin.Voices.Select(speaker,out pitch) : null;
            queue.Add(new Line { Owner=this, Anchor=speaker ? speaker.transform : anchor, Visible=visible,
                Text=text, Voice=voice ?? "narrator", Pitch=voice==null ? 0 : pitch });
            Plugin.Voices.StopPlayingReactions();
        }

        static Line Nearest(Line except=null)
        {
            var player=PlayerCharacterController.Instance;
            Line nearest=null;
            float best=float.PositiveInfinity;
            foreach(var line in queue)
            {
                if(line==except)continue;
                float distance=player && line.Anchor
                    ? (player.transform.position-line.Anchor.position).sqrMagnitude
                    : float.PositiveInfinity;
                if(nearest==null || distance<best){nearest=line;best=distance;}
            }
            return nearest;
        }

        internal static void Tick()
        {
            if(!Pending)return;
            // A mute also reveals queued Echoes captions. Native captions belong to the game.
            for(int i=0;i<queue.Count;)
            {
                var line=queue[i];
                try { if(line.Eligible()){i++;continue;} }
                catch(Exception e){line.Owner.LastError=e.GetBaseException().Message;}
                Remove(line,true);
            }
            if(!Pending)return;
            if(active==null)
            {
                var candidate=Nearest();
                // Native displays need a layout frame. Let same-frame observations join
                // an Echoes delivery before committing to the first synthesis request.
                if(candidate.Frame==Time.frameCount && candidate.Visible==null)return;
                active=candidate;
            }
            var next=active;
            try
            {
                // Prepare at most one additional line while the current speaker is audible.
                // Selection and visibility are checked again before its first clip.
                if(next.Playing && next.Stream?.Done==true && !next.Stream.Failed && queue.Count>1 &&
                    !queue.Exists(other=>other!=next && other.Stream!=null)){
                    var following=Nearest(next);
                    if(following!=null && following.Frame!=Time.frameCount && following.Steps==null)
                        following.Stream=new LiveSpeech(following.Owner.speechAddress,following.Voice,following.Text);
                }
                if(next.Steps==null)next.Steps=next.Owner.Speak(next);
                if(next.Steps.MoveNext())return;
            }
            catch(Exception e){next.Owner.LastError=e.GetBaseException().Message;}
            Remove(next,true);
        }

        IEnumerator Speak(Line line)
        {
            if(line.ShowPlaceholder)line.Draw?.Invoke("…",true);
            if(measuring!=null && line.Key==measuring+"/npc" && captionMs>=0)
                queueMs=Math.Max(0,Elapsed()-captionMs);
            var stream=line.Stream??=new LiveSpeech(speechAddress,line.Voice,line.Text);
            int consumed=0;
            float resumeAt=float.NegativeInfinity;
            JArray fallback=null;
            while(voicesEnabled())
            {
                JToken part;
                byte[] bytes;
                if(fallback==null)
                {
                    // Read the completion flag before draining. The last frame may arrive
                    // between the two reads. Never skip an already published clip.
                    bool done=stream.Done;
                    if(stream.Take(out var clip)){part=clip.Part;bytes=clip.Wave;}
                    else if(!done){yield return null;continue;}
                    else if(!stream.Failed)yield break;
                    else
                    {
                        // Only replay the synthesis request. Ignore already consumed sections.
                        var request=line.Request=NativeConversation.Post(speechAddress,new {voice=line.Voice,text=line.Text});
                        request.timeout=40;
                        var operation=request.SendWebRequest();
                        while(!operation.isDone)yield return null;
                        if(request.responseCode!=200){
                            LastError=NativeConversation.Error(request,"Speech request returned HTTP "+request.responseCode);
                            yield break;
                        }
                        fallback=JArray.Parse(request.downloadHandler.text);
                        request.Dispose();line.Request=null;
                        continue;
                    }
                }
                else
                {
                    if(consumed>=fallback.Count)yield break;
                    part=fallback[consumed];
                    bytes=Convert.FromBase64String((string)part["audio"]??"");
                }
                // Prepare while the speaker takes a breath. Recheck visibility and
                // proximity before playing a queued native remark after the pause.
                while(Time.unscaledTime < resumeAt || (!line.Playing && line.Visible!=null && BetweenSpeakers))
                    yield return null;
                if(!line.Playing && Nearest()!=line){active=null;yield return null;}
                int pitch=(bool?)part["narrated"]==true?0:line.Pitch;
                consumed++;
                if (!(part["cues"] is JArray cues) || !StartClip(bytes,pitch)) yield break;
                if(!line.Playing){
                    transport=fallback==null?"WebSocket":"HTTP";
                    if(measuring!=null && line.Key==measuring+"/npc" && playMs<0)playMs=Elapsed();
                }
                line.Playing=true;
                int next=0, observed=0, lastEnd=0;
                uint furthest=0;
                float appliedPitch=0,mixPeak=0,clipStart=Time.realtimeSinceStartup,firstSignal=-1;
                DSP meter=default;
                if(Witness!=null){
                    channel.getPitch(out appliedPitch);
                    if(channel.getDSP(CHANNELCONTROL_DSP_INDEX.FADER,out meter)==RESULT.OK)meter.setMeteringEnabled(false,true);
                }
                while (voicesEnabled() && channel.isPlaying(out bool on) == RESULT.OK && on)
                {
                    if (channel.getPosition(out uint ms,TIMEUNIT.MS) == RESULT.OK)
                    {
                        if(meter.hasHandle()&&meter.getMeteringInfo(IntPtr.Zero,out var levels)==RESULT.OK&&levels.peaklevel!=null)
                            for(int ch=0;ch<levels.numchannels;ch++)mixPeak=Math.Max(mixPeak,levels.peaklevel[ch]);
                        if(firstSignal<0 && mixPeak>0.0001f)firstSignal=Time.realtimeSinceStartup;
                        furthest = Math.Max(furthest,ms);
                        int previous = next;
                        while (next < cues.Count && (int)cues[next]["ms"] <= ms)
                            lastEnd = Math.Max(lastEnd,Math.Min(line.Text.Length,(int)cues[next++]["end"]));
                        if (next != previous)
                        {
                            if (lastEnd < line.Text.Length && line.Text[lastEnd] == '*') lastEnd++;
                            line.Draw?.Invoke(line.Text.Substring(0,lastEnd),true);
                            observed++;
                        }
                    }
                    yield return null;
                }
                ReleaseClip();
                // Wait only between sentence clips. Never delay the first or the end of a turn.
                int end=(int)part["end"];
                if(end>0 && end<=line.Text.Length && ".!?…".IndexOf(line.Text[end-1])>=0)
                    resumeAt=Time.unscaledTime+.18f;
                if (Witness != null)
                using(var sha=SHA256.Create())
                    Witness(new JObject {["line"]=line.Key,["voice"]=(string)part["voice"],["pitch"]=pitch,
                        ["clipStart"]=clipStart,["firstSignal"]=firstSignal,["transport"]=fallback==null?"WebSocket":"HTTP",
                        ["channelPitch"]=appliedPitch,["mixPeak"]=mixPeak,["waveSha256"]=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),
                        ["narrated"]=(bool)part["narrated"],["positionMs"]=(int)furthest,["captionSteps"]=observed,
                        ["wordCues"]=cues.Count,["timing"]=(string)part["timing"],
                        ["text"]=line.Text.Substring((int)part["start"],(int)part["end"]-(int)part["start"])});
            }
        }

        bool StartClip(byte[] bytes,int pitch)
        {
            if (bytes.Length < 44) return false;
            var core=RuntimeManager.CoreSystem;
            var result=RuntimeManager.StudioSystem.getBus("bus:/",out var bus);
            if(result!=RESULT.OK){LastError="FMOD master bus: "+result;return false;}
            result=bus.getChannelGroup(out var group);
            if(result!=RESULT.OK){LastError="FMOD master channel group: "+result;return false;}
            var info=new CREATESOUNDEXINFO {cbsize=Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),length=(uint)bytes.Length};
            result=core.createSound(bytes,MODE.OPENMEMORY|MODE.CREATESAMPLE|MODE._2D|MODE.LOOP_OFF,ref info,out sound);
            if(result!=RESULT.OK){LastError="FMOD WAV decode: "+result;return false;}
            result=core.playSound(sound,group,true,out channel);
            if(result==RESULT.OK)result=channel.setPitch((float)Math.Pow(2,pitch/12.0));
            if(result==RESULT.OK)result=channel.setPaused(false);
            if(result==RESULT.OK)return true;
            LastError="FMOD speech playback: "+result;ReleaseClip();return false;
        }
        void ReleaseClip()
        {
            if (channel.hasHandle()) { channel.stop(); channel=default; }
            if (sound.hasHandle()) { sound.release(); sound=default; }
        }
        static void Remove(Line line,bool reveal)
        {
            if(!queue.Remove(line))return;
            if(active==line)active=null;
            var owner=line.Owner;
            if(line.Request!=null)
            {
                line.Request.Abort();line.Request.Dispose();line.Request=null;
            }
            line.Stream?.Dispose();
            if(line.Playing){owner.ReleaseClip();finishedAt=Time.unscaledTime;}
            if(reveal)
            {
                try { line.Draw?.Invoke(line.Text,false); }
                catch(Exception e){owner.LastError=e.GetBaseException().Message;}
            }
        }

        internal void Stop(bool reveal=false)
        {
            foreach(var line in queue.FindAll(item=>item.Owner==this))Remove(line,reveal);
        }

        internal static void Reset()
        {
            while(Pending)Remove(queue[0],false);
            finishedAt=float.NegativeInfinity;
            LiveSpeech.Shutdown();
        }
    }
}
