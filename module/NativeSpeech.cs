using System;
using HarmonyLib;
using UnityEngine;
using _Mirthwood.Scripts.Demo.Combat;

namespace Mirthwood.Echoes
{
    internal static class NativeSpeech
    {
        static ConversationSpeech speech;
        static bool installed, warned;

        internal static void Install(Plugin host,Harmony harmony)
        {
            var run=IsolatedGameRun.Active;
            if(run!=null && (!run.PrivateDiagnostics || !run.PathsMatch()))return;
            speech=run==null ? new ConversationSpeech(host)
                : new ConversationSpeech(host,run.TalkAddress+"voices/speech");
            NativeSpeechCapture.Install(harmony);
            installed=true;
        }

        internal static void Offer(Character speaker,string text,Func<bool> visible,Transform anchor=null)
        {
            if(!installed || Plugin.Voices?.Enabled!=true || string.IsNullOrWhiteSpace(text) ||
                visible==null || !visible() || (!ReferenceEquals(speaker,null) && !speaker))return;
            if(IsolatedGameRun.Active!=null && !IsolatedGameRun.Active.PathsMatch())return;
            // Match the speech endpoint's input limit without splitting a surrogate pair.
            while(text.Length>1200)
            {
                int end=text.LastIndexOf(' ',1199);
                if(end<600)end=char.IsHighSurrogate(text[1199]) ? 1199 : 1200;
                speech.OfferNative(speaker,text.Substring(0,end),visible,anchor);
                text=text.Substring(end).TrimStart();
            }
            if(text.Length!=0)speech.OfferNative(speaker,text,visible,anchor);
        }

        internal static void Tick()
        {
            if(!installed)return;
            // Observe even while muted so re-enabling voices cannot replay old displays.
            try { NativeSpeechCapture.Tick(); }
            catch(Exception e){Warn(e);}
        }

        internal static void Reset()
        {
            ConversationSpeech.Reset();
            if(!installed)return;
            try { NativeSpeechCapture.Reset(); }
            catch(Exception e){Warn(e);}
        }

        static void Warn(Exception e)
        {
            if(warned)return;
            warned=true;
            Debug.LogWarning("Echoes native speech unavailable. "+e.GetBaseException().Message);
        }
    }
}
