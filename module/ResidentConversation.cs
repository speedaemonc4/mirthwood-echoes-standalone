using System;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using _Mirthwood.Scripts.Demo;
using _Mirthwood.Scripts.Demo.CharacterOverheadUI;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Demo.Weather;

namespace Mirthwood.Echoes
{
    // Only a nearby native opening can acquire this slot. No polling for potential partners.
    internal sealed class ResidentSession
    {
        sealed class Member
        {
            internal readonly NPCController Npc;
            internal readonly NPCChatController Chat;
            internal readonly OverheadUIController Board;
            internal readonly string Owner, Id;

            internal Member(NPCController npc)
            {
                Npc = npc;
                Chat = npc.GetComponent<NPCChatController>();
                Board = OverheadSpeech.Board(npc);
                Owner = Plugin.Owner(npc);
                Id = npc.CharacterInfo.id;
            }

            internal bool Present => Npc && Chat && Board && Board.OverheadText && Board.OverheadText.enabled &&
                !string.IsNullOrEmpty(Owner) && !string.IsNullOrEmpty(Id) &&
                Npc.CharacterInfo?.id == Id && Plugin.Owner(Npc) == Owner && !GroupGathering.Holds(Chat);
            internal bool Speaking => Board.OverheadText.isActiveAndEnabled;
        }

        static ResidentSession current;
        static float availableAt;
        readonly string session = Guid.NewGuid().ToString(), play = NativeCues.Session;
        readonly int day = Mathf.FloorToInt(DayNightCycle.Instance.Now);
        readonly JArray history = new JArray();
        Member speaker, listener;
        ResidentExchange turn;
        UnityWebRequest request;
        float deadline, requestAt, showAt;
        string words, topic;
        NativeSpeechCapture.Display reveal;
        JoinReservation reservation;

        ResidentSession(ResidentExchange first)
        {
            turn = first;
            speaker = new Member(first.Speaker);
            listener = new Member(first.Listener);
        }

        static bool Gameplay => Plugin.CanObserveApproach && !QuestPanel.Active &&
            GameState.GetCurrentState(1) == GameState.State.Gameplay && !GameState.IsPaused &&
            PlayerCharacterController.Instance && !PlayerCharacterController.Instance.DataContainer.data.InCombat;
        static bool Allowed()
        {
            var run = IsolatedGameRun.Active;
            return run == null || (run.PrivateDiagnostics && run.TalkAddress != null && run.PathsMatch());
        }

        bool Together()
        {
            var player = PlayerCharacterController.Instance;
            return player && SpeakerPerception.SameWorkFloor(player.transform.position,speaker.Npc.transform.position) &&
                SpeakerPerception.SameWorkFloor(player.transform.position,listener.Npc.transform.position);
        }

        bool Valid => play == NativeCues.Session && DayNightCycle.Instance &&
            day == Mathf.FloorToInt(DayNightCycle.Instance.Now) && turn != null && turn.Speaker == speaker.Npc &&
            turn.Listener == listener.Npc && speaker.Present && listener.Present && turn.Valid;

        internal static bool TryStart(ResidentExchange first)
        {
            if(current != null || first == null || Time.unscaledTime < availableAt || !Gameplay ||
                !NativeSpeechCapture.TracksBoards || !Allowed() || Plugin.World() == null) return false;
            var pair = new ResidentSession(first);
            if(!pair.Valid || pair.speaker.Id == pair.listener.Id || pair.speaker.Speaking ||
                pair.listener.Speaking || !pair.Together()) return false;
            current = pair;
            return true;
        }

        // The game's own Update handles stopping and resuming an agent that is chatting.
        internal static bool Holds(ChatController chat) => current != null && chat &&
            (current.speaker.Chat == chat || current.listener.Chat == chat);

        internal static NPCController Partner(NPCController npc)
        {
            if(!npc || current == null) return null;
            if(npc == current.speaker.Npc) return current.listener.Npc;
            return npc == current.listener.Npc ? current.speaker.Npc : null;
        }

        internal static bool CanJoin(NPCController npc) => Partner(npc) && current.history.Count > 0 &&
            current.reveal == null && current.Valid;

        // Let identity lookup and UI preparation finish without spending the next
        // native turn. A stale coroutine cannot release a newer pair's reservation.
        sealed class JoinReservation : IDisposable
        {
            readonly ResidentSession pair;
            readonly float started = Time.unscaledTime;
            internal readonly NPCController Selected;
            internal bool Expired => Time.unscaledTime - started >= 12f;

            internal JoinReservation(ResidentSession pair, NPCController selected)
            {
                this.pair = pair;
                Selected = selected;
            }

            public void Dispose()
            {
                if(pair.reservation != this) return;
                pair.reservation = null;
                // Only the board wait pauses. The HTTP request keeps its own timeout.
                if(pair.words != null) pair.deadline += Time.unscaledTime - started;
            }
        }

        internal static IDisposable ReserveJoin(NPCController npc)
        {
            if(!Gameplay || !CanJoin(npc) || current.reservation != null || !current.Together()) return null;
            return current.reservation = new JoinReservation(current,npc);
        }

        internal static bool TryJoin(NPCController npc, out NPCController partner, out JArray transcript)
        {
            partner = null;
            transcript = null;
            if(!Gameplay || !CanJoin(npc) || current.reservation == null || current.reservation.Expired ||
                current.reservation.Selected != npc || !current.Together()) return false;
            partner = Partner(npc);
            transcript = (JArray)current.history.DeepClone();
            Close();
            return true;
        }

        internal static void Reset()
        {
            Close();
            availableAt = 0;
        }

        static void Close(bool failed = false)
        {
            var pair = current;
            if(pair == null) return;
            current = null;
            availableAt = Time.unscaledTime + (failed ? 30f : 2f);
            try { pair.reveal?.Cancel(); }
            finally { pair.DisposeRequest(); }
        }

        void DisposeRequest()
        {
            var pending = request;
            request = null;
            if(pending == null) return;
            using(pending)
                if(!pending.isDone) pending.Abort();
        }

        internal static void Tick()
        {
            if(current == null) return;
            try
            {
                if(!Gameplay || !current.Valid) { Close(); return; }
                if(current.reservation != null)
                {
                    if(!current.reservation.Expired) return;
                    current.reservation.Dispose();
                }
                current.Advance();
            }
            catch(Exception error)
            {
                Close(true);
                Debug.LogWarning("Echoes resident conversation ended: " + error.GetType().Name);
            }
        }

        void Begin()
        {
            if(!Allowed() || !Together()) { Close(); return; }
            var awareness = WorldAwareness.Capture(speaker.Npc);
            if(awareness == null)
            {
                // On 1.2.9 a resident without a shop may have no observation snapshot.
                // Bind only the live identity and day. Do not enable legacy observation hooks.
                var live = Plugin.World();
                if(live == null) { Close(); return; }
                var snapshot = JObject.FromObject(live);
                awareness = new JObject {
                    ["world"] = snapshot, ["day"] = snapshot["day"].DeepClone(),
                    ["owner"] = speaker.Owner, ["nativeId"] = speaker.Id
                };
            }
            var world = awareness["world"];
            if(world == null) { Close(); return; }
            GroupGathering.Face(speaker.Npc,listener.Npc.transform.position);
            GroupGathering.Face(listener.Npc,speaker.Npc.transform.position);
            var address = IsolatedGameRun.Active?.TalkAddress ?? "http://127.0.0.1:17841/api/";
            request = NativeConversation.Post(address + "dialogue/resident",new {
                id = Guid.NewGuid().ToString(), session, speechVoice = ConversationSpeech.PreviewVoice(speaker.Npc),
                target = new { world, owner = speaker.Owner, nativeId = speaker.Id },
                listener = new { owner = listener.Owner, nativeId = listener.Id },
                topic = turn.Topic, spokenCards = turn.SpokenCards, category = turn.Category, worldAwareness = awareness,
                history = history.Select(line => new { nativeId = (string)line["nativeId"], words = (string)line["text"] })
            });
            request.timeout = 20;
            deadline = Time.unscaledTime + request.timeout;
            request.SendWebRequest();
        }

        void Advance()
        {
            float now = Time.unscaledTime;
            if(reveal != null) { CheckDisplay(now); return; }
            if(words == null)
            {
                if(request == null)
                {
                    if(now >= requestAt) Begin();
                    return;
                }
                if(!request.isDone)
                {
                    if(now >= deadline) Close(true);
                    return;
                }
                if(request.responseCode != 200) { Close(true); return; }
                var reply = JObject.Parse(request.downloadHandler.text);
                DisposeRequest();
                words = (string)reply["words"];
                topic = (string)reply["topic"];
                if(string.IsNullOrWhiteSpace(words) || words.Length > 320 || string.IsNullOrWhiteSpace(topic)) { Close(true); return; }
                deadline = now + 12f;
            }
            // A previous caption, including a stock remark, owns its board through the fade.
            if(now > deadline) { Close(); return; }
            if(now < showAt || speaker.Speaking || listener.Speaking) return;
            // Prepare the next line early, but hold its caption and native score together
            // until the previous voice has finished, even if a different pair took over.
            if(Plugin.Voices?.Enabled == true && ConversationSpeech.WaitingForSpeech) return;
            if(!Together()) { Close(); return; }
            reveal = new NativeSpeechCapture.Display();
            deadline = now + 2f;
            // This native display is also the only entry into the nearest-speaker audio queue.
            speaker.Board.ShowOverheadText(Markup(words),reveal.Finished);
        }

        void CheckDisplay(float now)
        {
            var label = speaker.Board.OverheadText;
            if(now > deadline || reveal.Retired || !reveal.PendingBoard || !speaker.Speaking || !Together())
            {
                Close();
                return;
            }

            // Current binds the TMP source. The native fade can add formatting a
            // frame after the first glyphs appear, invalidating an early binding
            // before the speech queue sees it. Wait for readable ink first.
            const float readableAlpha = .75f;
            if(label.canvasRenderer.GetInheritedAlpha() * label.color.a < readableAlpha ||
                label.havePropertiesChanged || label.textInfo.characterCount == 0) return;
            if(!reveal.Current()) { Close(); return; }
            if(!reveal.Visible()) return;

            // Consume exactly once after the visible handoff. Never retry a rejected or partial effect.
            var delivered = turn;
            turn = null;
            var next = delivered.Deliver(topic);
            if(!delivered.Delivered && topic != "None") { Close(); return; }
            // None can include unclassified speech. Capture strips actions from
            // the visible words even when this turn has no score or return card.
            reveal.PendingBoard = null;
            reveal = null;
            if(next == null) { Close(); return; }
            history.Add(JObject.FromObject(new {
                owner = speaker.Owner, nativeId = speaker.Id, name = speaker.Npc.CharacterInfo.name, topic, text = words
            }));
            if(history.Count > 8) history.RemoveAt(0);
            requestAt = now + .85f;
            showAt = now + Mathf.Clamp(1.1f + words.Length / 15f,2.5f,9f);
            words = topic = null;
            var prior = speaker;
            speaker = listener;
            listener = prior;
            turn = next;
        }

        static string Markup(string line)
        {
            var safe = line.Replace("<","‹").Replace(">","›");
            var result = new StringBuilder(safe);
            foreach(var span in ActionNotation.Find(safe).AsEnumerable().Reverse())
            {
                result.Remove(span.End,1).Insert(span.End,"</i>");
                result.Remove(span.Open,1).Insert(span.Open,"<i>");
            }
            return result.ToString();
        }
    }
}
