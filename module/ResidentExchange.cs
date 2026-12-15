using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Demo.GameModules;
using _Mirthwood.Scripts.Demo.Tests;
using Card = _Mirthwood.Scripts.Demo.ScriptableObjects.DnaData.Dna;

namespace Mirthwood.Echoes
{
    // One line, on the Unity thread. Only the session displaying this token can spend it.
    internal sealed class ResidentExchange
    {
        static readonly MethodInfo Receive = AccessTools.Method(typeof(NPCChatController), "ReceiveChat",
            new[] { typeof(Card), typeof(ChatController), typeof(bool) });
        static readonly MethodInfo Debit = AccessTools.Method(typeof(NPCChatController), "DecreaseSocialNeed");
        static readonly FieldInfo LastScore = AccessTools.Field(typeof(ChatController), "_scoreOfLastReceived");
        static readonly FieldInfo Spouse = AccessTools.Field(typeof(SpouseManager), "npcCharacter");
        static ResidentExchange deciding;
        static long generation;

        readonly NPCChatController sender, receiver;
        readonly string session, speakerId, listenerId;
        readonly long serial;
        bool spent;
        Card response;
        string[] spokenCards;
        internal string[] SpokenCards => spokenCards ?? (spokenCards = SharedCards(sender, receiver));
        internal NPCController Speaker { get; }
        internal NPCController Listener { get; }
        internal string Topic { get; }
        internal string Category { get; }
        internal bool Delivered { get; private set; }
        internal string Reaction { get; private set; }

        ResidentExchange(NPCChatController from, NPCChatController to, Card card, long serial)
        {
            sender = from;
            receiver = to;
            Speaker = (NPCController)from.Character;
            Listener = (NPCController)to.Character;
            speakerId = Speaker.CharacterInfo.id;
            listenerId = Listener.CharacterInfo.id;
            session = NativeCues.Session;
            this.serial = serial;
            Topic = card.name;
            Category = card.category.ToString();
        }

        internal static void Install(Harmony hooks)
        {
            if (typeof(NPCController).Assembly.ManifestModule.ModuleVersionId !=
                new Guid("f92e337a-63f8-46f5-a77a-758899745270") ||
                Receive == null || Debit == null || LastScore == null || Spouse == null) return;
            // Install the response guard first. An unpatched opening always runs vanilla.
            hooks.CreateClassProcessor(typeof(Return)).Patch();
            hooks.CreateClassProcessor(typeof(Opening)).Patch();
        }

        // Keep ChatStarted, target assignment and PickChatAction intact. The original send
        // is still the fallback, with the same card and no second random draw.
        [HarmonyPatch(typeof(NPCChatController), "StartInteraction")]
        static class Opening
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var signature = new[] { typeof(Card) };
                var send = AccessTools.Method(typeof(ChatController), "SendInteraction", signature);
                var npcSend = AccessTools.Method(typeof(NPCChatController), "SendInteraction", signature);
                int calls = 0;
                foreach (var code in instructions) {
                    if (code.Calls(send) || code.Calls(npcSend)) {
                        calls++;
                        code.opcode = OpCodes.Call;
                        code.operand = AccessTools.Method(typeof(ResidentExchange), nameof(Offer));
                    }
                    yield return code;
                }
                if (calls != 1) throw new InvalidOperationException("Unrecognized resident opening.");
            }
        }

        static void Offer(NPCChatController from, Card card)
        {
            try {
                if (from.chatTarget is NPCChatController to && to && to.chatTarget == from &&
                    from.Character is NPCController a && to.Character is NPCController b &&
                    a && b && a != b && a.CharacterInfo != null && b.CharacterInfo != null &&
                    !from.IsChatting && !ResidentSession.Holds(to) && card != null) {
                    var turn = new ResidentExchange(from, to, card, generation + 1);
                    if (turn.Valid && NPCChatController.IsWithin(from, to, 3f) &&
                        turn.AcceptsPrompt(card) &&
                        from.GetDialogueData() == null && to.GetDialogueData() == null &&
                        ResidentSession.TryStart(turn)) {
                        generation = turn.serial;
                        return;
                    }
                }
            } catch (Exception error) {
                Debug.LogWarning("Echoes resident opening declined. " + error.GetBaseException().Message);
            }
            from.SendInteraction(card);
        }

        internal bool Valid {
            get {
                if (!Plugin.ReplacesTalk || !ResidentSchedule.Solo || session != NativeCues.Session ||
                    !sender || !receiver || !Speaker || !Listener || sender.chatTarget != receiver || receiver.chatTarget != sender ||
                    string.IsNullOrEmpty(speakerId) || string.IsNullOrEmpty(listenerId) || speakerId == listenerId ||
                    !PlayerCharacterController.Instance || !Camera.main) return false;
                var origin = PlayerCharacterController.Instance.transform.position;
                return Eligible(sender, Speaker, speakerId, origin) && Eligible(receiver, Listener, listenerId, origin) &&
                    Plugin.Owner(Speaker) != Plugin.Owner(Listener) && NPCChatController.CanKeepChatting(sender, receiver) &&
                    GroupGathering.ClearSight(origin, Speaker.transform.position) &&
                    GroupGathering.ClearSight(origin, Listener.transform.position) &&
                    GroupGathering.ClearSight(Speaker.transform.position, Listener.transform.position);
            }
        }

        static bool Eligible(NPCChatController chat, NPCController npc, string id, Vector3 origin)
        {
            if (chat.Character != npc || !chat.isActiveAndEnabled || !chat.chatEnabled || chat.GetIsBusy() ||
                GroupGathering.Holds(chat) || npc.IsYouth || npc.HasDialogue || npc.IsHired() ||
                npc.CharacterInfo?.id != id || npc.CharacterInfo.relationships == null ||
                npc.CharacterInfo.personality?.values == null || npc.CharacterInfo.personality.values.Length < 6 ||
                npc.CharacterInfo.mood == null || !chat.dnaData || chat.dnaData.chatActions == null ||
                (npc.transform.position - origin).sqrMagnitude > 144f ||
                !ResidentSchedule.SafeOrdinary(npc) || ResidentSchedule.SeedPriority(npc) ||
                string.IsNullOrEmpty(Plugin.Owner(npc))) return false;
            var point = Camera.main.WorldToViewportPoint(npc.transform.position);
            return point.z > 0 && point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1;
        }

        // Advertise the same exact names that can be graded, in native speaker order.
        // A duplicated name on either side has no unambiguous performed action.
        static string[] SharedCards(NPCChatController from, NPCChatController to)
        {
            var names = new List<string>();
            foreach (var card in from.dnaData.chatActions) {
                if (card != null && MatchingCard(from, card.name) != null &&
                    MatchingCard(to, card.name)?.category == card.category) names.Add(card.name);
            }
            return names.ToArray();
        }

        bool AcceptsPrompt(Card prompt) => Array.IndexOf(SpokenCards, prompt.name) >= 0 &&
            MatchingCard(sender, prompt.name)?.category == prompt.category;

        static Card MatchingCard(NPCChatController chat, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name == "None") return null;
            Card found = null;
            foreach (var card in chat.dnaData.chatActions) {
                if (card == null || card.name != name) continue;
                if (found != null || card.category == Card.DnaCategories.None) return null;
                found = card;
            }
            return found;
        }

        internal ResidentExchange Deliver(string spokenTopic)
        {
            if (spent || deciding != null) return null;
            spent = true;
            try {
                if (serial != generation || !Valid || !ResidentSession.Holds(sender) || !ResidentSession.Holds(receiver) ||
                    sender.GetDialogueData() != null || receiver.GetDialogueData() != null) return null;
                // The performed card may differ from the prompt. Require both the
                // advertised snapshot and a fresh, unambiguous match at delivery.
                if (Array.IndexOf(SpokenCards, spokenTopic) < 0) return null;
                var card = MatchingCard(receiver, spokenTopic);
                if (card == null || MatchingCard(sender, spokenTopic)?.category != card.category) return null;
                var listener = Listener.CharacterInfo;
                if (listener.relationships.IsPlayersSpouse() && (!MirthwoodPlayer.Instance.SpouseManager ||
                    !ReferenceEquals(Spouse.GetValue(MirthwoodPlayer.Instance.SpouseManager), Listener))) return null;

                // Only speech already on screen spends desire and changes the listener's record.
                Debit.Invoke(sender, null);
                DnaTesting.ScoreAction(card, listener, Speaker.CharacterInfo, out float score, false);
                Delivered = true;
                Reaction = score > 0 ? "warm" : score < 0 ? "cool" : "neutral";
                LastScore.SetValue(receiver, score);
                Decide(card);
                if (response == null) return null;
                var next = new ResidentExchange(receiver, sender, response, serial);
                return next.AcceptsPrompt(response) ? next : null;
            } catch (Exception error) {
                Debug.LogWarning("Echoes ended a resident exchange. " + error.GetBaseException().Message);
                return null;
            }
        }

        void Decide(Card card)
        {
            // 1.2.9 yields the base presentation/scoring iterator, then a delay, then
            // CanKeepChatting, the social roll and PickResponseChatAction. Never run
            // the base iterator again. Keep the real decision, including a null stop.
            var routine = (IEnumerator)Receive.Invoke(receiver, new object[] { card, sender, false });
            try {
                if (!routine.MoveNext() || !(routine.Current is IEnumerator presentation)) return;
                (presentation as IDisposable)?.Dispose();
                if (!routine.MoveNext() || !(routine.Current is WaitForSeconds)) return;
                deciding = this;
                if (routine.MoveNext()) response = null;
            } finally {
                deciding = null;
                (routine as IDisposable)?.Dispose();
            }
        }

        [HarmonyPatch(typeof(NPCChatController), "SendInteraction", typeof(Card))]
        static class Return
        {
            static bool Prefix(NPCChatController __instance, Card __0)
            {
                var turn = deciding;
                if (turn == null || __instance != turn.receiver) return true;
                if (__instance.chatTarget == turn.sender) turn.response = __0;
                return false;
            }
        }
    }
}
