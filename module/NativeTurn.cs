using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Text;
using UnityEngine.Networking;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mirthwood.Echoes
{
    internal sealed partial class NativeConversation
    {
        // A prepare response is ordinary JSON, optionally preceded by one complete
        // opening. Buffer bytes until a newline, including split UTF-8 characters.
        sealed class PrepareStream : DownloadHandlerScript
        {
            readonly MemoryStream bytes=new MemoryStream();
            public string Opening { get; private set; }
            public string Result => Encoding.UTF8.GetString(bytes.ToArray());
            public PrepareStream():base(new byte[4096]){}
            protected override bool ReceiveData(byte[] data,int size)
            {
                if(size==0)return true;
                if(data==null || bytes.Length+size>512*1024)return false;
                int split=Opening==null?Array.IndexOf(data,(byte)10,0,size):-1;
                if(split<0){bytes.Write(data,0,size);return true;}
                bytes.Write(data,0,split);
                if(Result.StartsWith("{\"opening\":",StringComparison.Ordinal)){
                    try{Opening=(string)JObject.Parse(Result)["opening"];}
                    catch(Newtonsoft.Json.JsonException){return false;}
                    if(string.IsNullOrWhiteSpace(Opening)||Opening.Length>160)return false;
                    bytes.SetLength(0);
                }else bytes.WriteByte(10);
                bytes.Write(data,split+1,size-split-1);
                return true;
            }
        }

        string openingId,openingText;
        void BeginOpening(string id,string line)
        {
            if(openingId==id)return;
            openingId=id;openingText=line;
            ShowResidentReply(line,false,line);
            ConversationSpeech.Caption(id);
            speech.Say(id+"/npc",resident,line,(heard,partial)=>{
                if(openingId==id && openingText==line)ShowResidentReply(heard,partial,line);
            },showPlaceholder:false);
        }

        bool SameResident(int epoch)
        {
            if(epoch!=generation||!Visible||resident?.CharacterInfo==null||!resident.isActiveAndEnabled)return false;
            var target=JObject.FromObject(targetIdentity);var world=Plugin.World();
            if(world==null)return false;
            var now=JObject.FromObject(world);
            return new[]{"slot","created","player","memorySession"}.All(key=>JToken.DeepEquals(now[key],target["world"]?[key]))&&
                (string)target["owner"]==Plugin.Owner(resident)&&(string)target["nativeId"]==resident.CharacterInfo.id;
        }
        void CapturePlayerTurn(string words)
        {
            if((string)submittedTurn?["text"]==words)return;
            submittedTurn=new JObject{["text"]=words,["context"]=NativeCues.Binding(freshCue,resident,conversationId),
                ["worldAwareness"]=WorldAwareness.Capture(resident,interruption?.AtStart)};
        }
        void Retry(string message,string note){busy=false;accepted=null;Edit(message,note);}
        void RecoverTalk(string original,string note)
        {
            if(phase!=Phase.Reading){Retry(original,note);return;}
            busy=false;accepted=null;pendingFinish=original;phaseFrame=Time.frameCount;ReadingHint();
        }
        void PlayerLine(string id,string text)
        {
            var bubble=playerBubble;
            speech.Say(id+"/player",_Mirthwood.Scripts.Demo.Combat.PlayerCharacterController.Instance,text,
                (heard,partial)=>{if(playerBubble==bubble&&bubble.Visible&&!bubble.Editing)bubble.ShowSpoken(text,heard,partial);},false);
        }
        void DisplayTalk(string id,string reply,JObject handoff,bool playerLeaves=false)
        {
            string kind=(string)handoff?["kind"];
            conversationOver=playerLeaves||kind=="ended"||kind=="unknown";
            phase=Phase.Reading;phaseFrame=Time.frameCount;
            ShowResidentReply(reply,false,reply);
            ConversationSpeech.Caption(id);
            if(openingId==id && (reply==openingText || reply.StartsWith(openingText+" ",StringComparison.Ordinal))){
                string lead=openingText;
                openingText=reply;
                if(reply.Length>lead.Length)
                    speech.Say(id+"/npc-tail",resident,reply.Substring(lead.Length+1),
                        (heard,partial)=>ShowResidentReply(lead+" "+heard,partial,reply),showPlaceholder:false);
            }else speech.Say(id+"/npc",resident,reply,(heard,partial)=>ShowResidentReply(heard,partial,reply),showPlaceholder:false);
            ReadingHint();
        }
        IEnumerator NativeTurn(string message,int epoch)
        {
            if(!SameResident(epoch)){if(epoch==generation)Close();yield break;}
            var outbox=exchange;JObject turn=null;
            try{
                CapturePlayerTurn(message);
                turn=outbox.Accept(message,positiveRun,submittedTurn["context"] as JObject,resident,submittedTurn["worldAwareness"] as JObject);
                submittedTurn=turn;freshCue=null;
            }catch(Exception){Retry(message,"Could not save this exchange. Enter to retry.");}
            if(turn==null)yield break;
            string id=(string)turn["id"],original=(string)turn["text"];
            if(original!=message){Retry(original,"An earlier exchange is pending. Enter to recover your original words.");yield break;}
            if(openingId!=id)openingId=openingText=null;
            ConversationSpeech.BeginTalk(id);
            PlayerLine(id,message);
            string stage="prepare";TalkResult result=null;
            float deadline=Time.realtimeSinceStartup+100;
            while(SameResident(epoch)){
                var values=resident.CharacterInfo.personality?.values;
                var payload=new {id,campaign,actor,text=message,context=turn["context"],reaction=result?.Reaction,handoff=result?.Handoff,supportsSpokenFarewells=true,
                    streamOpening=stage=="prepare",speechVoice=stage=="prepare"?ConversationSpeech.PreviewVoice(resident):null,
                    worldAwareness=stage=="prepare"?turn["worldAwareness"]:null,
                    returnCues=stage=="prepare"?turn["returnCues"]:null,playerImpression=stage=="prepare"?turn["playerImpression"]:null,
                    socialDesire=stage=="prepare"&&values?.Length>5?(float?)values[5]:null,
                    liveTopicFit=stage=="prepare"?TopicFit(resident,true):null};
                JObject answer=null;
                var stream=stage=="prepare"?new PrepareStream():null;
                using(var r=Post(Address+"dialogue/"+stage,payload,stream)){
                    active=r;r.timeout=85;
                    var operation=r.SendWebRequest();
                    if(stream!=null){
                        while(!operation.isDone && stream.Opening==null)yield return null;
                        if(epoch!=generation||!Visible)yield break;
                        if(stream.Opening!=null && (r.responseCode==0 || r.responseCode==200) && SameResident(epoch))BeginOpening(id,stream.Opening);
                    }
                    if(!operation.isDone)yield return operation;
                    if(epoch!=generation||!Visible)yield break;
                    active=null;
                    if(r.responseCode==425&&Time.realtimeSinceStartup<deadline){yield return new WaitForSecondsRealtime(.3f);continue;}
                    if(r.responseCode!=200){
                        string note="Connection interrupted. Enter to recover this exchange.";
                        if(stream==null)note=Error(r,note);
                        else try{note=(string)JObject.Parse(stream.Result)["error"]??note;}catch(Newtonsoft.Json.JsonException){}
                        RecoverTalk(message,note);yield break;
                    }
                    try{answer=JObject.Parse(stream?.Result??r.downloadHandler.text);}catch(Exception){RecoverTalk(message,"Could not read the reply. Enter to recover it.");}
                }
                if(answer==null)yield break;
                if(!SameResident(epoch))break;
                switch((string)answer["state"]){
                    case "pending":
                        if(Time.realtimeSinceStartup>deadline){Retry(message,"Still waiting. Enter to check this exchange.");yield break;}
                        yield return new WaitForSecondsRealtime(.4f);continue;
                    case "expired":
                        try{positiveRun=outbox.Acknowledge(id);}catch(Exception){RecoverTalk(message,"Enter to close the saved exchange.");yield break;}
                        Close();yield break;
                    case "complete":
                        try{positiveRun=outbox.Acknowledge(id);}catch(Exception){RecoverTalk(message,"Your reply was saved. Enter to recover it.");yield break;}
                        busy=false;accepted=null;submittedTurn=null;DisplayTalk(id,(string)answer["reply"],answer["handoff"] as JObject,(bool?)answer["playerLeaves"]==true);yield break;
                    case "failed":case "interrupted":
                        try{outbox.Acknowledge(id);}catch(Exception){Retry(message,"Could not close the interrupted exchange.");yield break;}
                        submittedTurn=null;Retry(message,((string)answer["error"]??"The reply was interrupted.")+" Enter to start a new exchange.");yield break;
                    case "ready":
                        try{
                            var choices=(JObject)answer["choices"];
                            var endings=(JObject)answer["endingChoices"]??choices;
                            foreach(string key in new[]{"warm","neutral","cool"})
                                if(string.IsNullOrWhiteSpace((string)choices[key])||string.IsNullOrWhiteSpace((string)endings[key]))throw new FormatException();
                            result=outbox.Apply(id,(string)answer["topic"],resident,(int?)answer["positiveDesireCostPercent"]??100);
                            string card=(string)result.Handoff?["action"];
                            var cardChoices=answer["cardChoices"] as JObject;
                            var lines=(string)result.Handoff?["kind"]=="ended"?endings:
                                (card==null?null:cardChoices?[card] as JObject)??choices;
                            DisplayTalk(id,(string)lines[result.Reaction=="unknown"?"neutral":result.Reaction],result.Handoff,(bool?)answer["playerLeaves"]==true);stage="finish";
                        }catch(Exception){Retry(message,"Could not confirm the native reaction. Enter to recover this exchange.");yield break;}
                        if(IsolatedGameRun.Active?.TalkAddress!=null&&interruptBeforeFinish){
                            interruptBeforeFinish=false;yield return new WaitForEndOfFrame();
                            testFirstVisible=Time.realtimeSinceStartup;testFirstBubble=npcBubble.VisibleText;Close();yield break;
                        }
                        continue;
                    default:Retry(message,"Unrecognized exchange state. Enter to recover.");yield break;
                }
            }
            if(epoch==generation)Close();
        }
    }
}
