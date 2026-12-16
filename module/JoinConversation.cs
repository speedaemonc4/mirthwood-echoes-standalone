using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using _Mirthwood.Scripts.Demo;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Demo.Items;

namespace Mirthwood.Echoes
{
    internal sealed partial class NativeConversation
    {
        // Only the supported resident session can offer a handover. This never
        // enables the older gathering hotkey or invites nearby bystanders.
        static readonly Guid JoinBuild = new Guid("f92e337a-63f8-46f5-a77a-758899745270");
        static readonly System.Reflection.MethodInfo JoinOptions = AccessTools.Method(typeof(PlayerChat), "GenerateOptions");
        NPCChatController offeredJoin;
        bool resolvingJoin;
        JArray overheard;
        GroupGathering.Guest addressee;

        static bool WithinReach(NPCController npc)
        {
            var player = PlayerCharacterController.Instance;
            if (!player || !npc || !ResidentSchedule.SafeOrdinary(npc) || ResidentSchedule.SeedPriority(npc) ||
                npc.IsYouth || npc.HasDialogue || npc.IsHired()) return false;
            var here = player.transform.position;
            var there = npc.transform.position;
            var chat = npc.GetComponent<NPCChatController>();
            var agent = npc.GetComponent<NavMeshAgent>();
            return (here - there).sqrMagnitude <= 9f && Mathf.Abs(here.y - there.y) <= 1f &&
                chat && chat.chatEnabled && !chat.GetIsBusy() && chat.GetDialogueData() == null &&
                agent && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isOnOffMeshLink &&
                SpeakerPerception.SameWorkFloor(here, there) && GroupGathering.ClearSight(here, there);
        }

        // Before selection only the native nearby list and distance ranking decide
        // which candidate wins. The actual menu and handover still require selection.
        static NPCController JoinPartner(PlayerChat player, NPCChatController chat) =>
            player && ReferenceEquals(Plugin.Selected.GetValue(player), chat) ? EligiblePartner(player, chat) : null;

        static NPCController EligiblePartner(PlayerChat player, NPCChatController chat)
        {
            if (!chat || !player || !PlayerCharacterController.Instance || !Plugin.CanObserveApproach ||
                typeof(NPCController).Assembly.ManifestModule.ModuleVersionId != JoinBuild ||
                !(chat.Character is NPCController npc) || !ResidentSession.CanJoin(npc) ||
                player.Character != PlayerCharacterController.Instance ||
                GameState.GetCurrentState(1) != GameState.State.Gameplay || GameState.IsPaused ||
                !GameState.AllowInput || StoryCardOpen || QuestPanel.Active || PlayerCharacterController.Instance.DataContainer.data.InCombat ||
                !WithinReach(npc)) return null;
            var other = ResidentSession.Partner(npc);
            return other != npc && WithinReach(other) ? other : null;
        }

        internal bool OfferJoin(PlayerChat player, NPCChatController chat, List<IContextMenu.Option> options)
        {
            offeredJoin = null;
            if (options.Any(o => o.Name == "Speak")) return false;
            var partner = JoinPartner(player, chat);
            if (!partner) return false;
            offeredJoin = chat;
            options.RemoveAll(o => o.Name == "Talk");
            options.Insert(0, new IContextMenu.Option("Join conversation", index => {
                if (index != 1 || resolvingJoin) return;
                if (!partner || JoinPartner(player, chat) != partner) {
                    JoinFailed(NativeCues.Session);
                    return;
                }
                host.StartCoroutine(PrepareJoin(player, chat, partner));
            }));
            return true;
        }

        // Steam 1.2.9 skips chatting candidates and delays their menu by 1.5s.
        // Change just those two reads. Movement, dialogue and all other callers
        // must continue to see both residents as occupied.
        [HarmonyPatch]
        static class JoinTarget
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PlayerChat), "SelectClosestNPC");
                yield return AccessTools.Method(typeof(PlayerChat), "SelectNPC");
            }

            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var getter = AccessTools.PropertyGetter(typeof(ChatController), nameof(ChatController.IsChatting));
                var codes = instructions.ToList();
                if (codes.Count(c => c.Calls(getter)) != 1) return codes;
                int index = codes.FindIndex(c => c.Calls(getter));
                // The candidate is on the stack. Keep any incoming labels on the first instruction.
                codes[index].opcode = OpCodes.Ldarg_0;
                codes[index].operand = null;
                codes.Insert(index + 1, CodeInstruction.Call(typeof(JoinTarget), nameof(Occupied)));
                return codes;
            }

            static bool Occupied(ChatController candidate, PlayerChat player) =>
                candidate.IsChatting && (!(candidate is NPCChatController chat) ||
                    !ResidentSession.Holds(chat) || !EligiblePartner(player, chat));
        }

        bool targetingInstalled;

        // A native menu can remain open across the first or last delivered line.
        internal void RefreshJoin()
        {
            // First update after the plugin has installed the session hooks.
            // Use its Harmony owner so plugin teardown removes both patches.
            if (!targetingInstalled) {
                targetingInstalled = true;
                if (typeof(NPCController).Assembly.ManifestModule.ModuleVersionId == JoinBuild) {
                    try { new Harmony(Plugin.Id).CreateClassProcessor(typeof(JoinTarget)).Patch(); }
                    catch (Exception error) {
                        Debug.LogWarning("Echoes could not enable walk-up Join. " + error.GetBaseException().Message);
                    }
                }
            }
            if (Visible || GroupActive || !Plugin.ReplacesTalk) return;
            var actor = PlayerCharacterController.Instance;
            var player = actor ? actor.GetComponent<PlayerChat>() : null;
            if (!player || !player.ContextMenuUI || !player.ContextMenuUI.IsVisible ||
                !(Plugin.Selected.GetValue(player) is NPCChatController chat)) return;
            if ((offeredJoin == chat) == (JoinPartner(player, chat) != null)) return;
            var options = (List<IContextMenu.Option>)JoinOptions.Invoke(player, null);
            player.ContextMenuUI.SetOptions(options.ToArray());
        }

        static GroupGathering.Guest InPlace(NPCController npc) => new GroupGathering.Guest {
            Npc = npc, Chat = npc.GetComponent<NPCChatController>(), Agent = npc.GetComponent<NavMeshAgent>(),
            Owner = Plugin.Owner(npc), NativeId = npc.CharacterInfo.id, Spot = npc.transform.position,
            Arrived = true, InPlace = true, PreviousFacing = npc.DataContainer.data.FacingDirection
        };

        void JoinFailed(string session)
        {
            if (session != NativeCues.Session || !Plugin.CanObserveApproach || QuestPanel.Active || StoryCardOpen ||
                GameState.GetCurrentState(1) != GameState.State.Gameplay || GameState.IsPaused ||
                !PlayerCharacterController.Instance || PlayerCharacterController.Instance.DataContainer.data.InCombat) return;
            host.StartCoroutine(GroupNotice("Could not join. Try again when Join conversation appears."));
        }

        IEnumerator PrepareJoin(PlayerChat player, NPCChatController chat, NPCController partner)
        {
            var session = NativeCues.Session;
            var selected = (NPCController)chat.Character;
            var pair = new[] { InPlace(selected), InPlace(partner) };
            string campaignKey = null;
            float deadline = Time.realtimeSinceStartup + 11f;
            bool Expired() => Time.realtimeSinceStartup >= deadline || !partner || !selected ||
                session != NativeCues.Session || Input.GetKeyDown(KeyCode.Escape) ||
                JoinPartner(player, chat) != partner || !pair.All(g => g.SameResident);

            resolvingJoin = true;
            try {
                // Hold only the selected session. Failed preparation returns it to the residents.
                using var reservation = ResidentSession.ReserveJoin(selected);
                if (reservation == null) yield break;
                foreach (var guest in pair) {
                    var identity = new { world = Plugin.World(), owner = guest.Owner, nativeId = guest.NativeId };
                    using (var request = Post(Address + "module/resolve", identity)) {
                        request.timeout = 5;
                        var operation = request.SendWebRequest();
                        while (!operation.isDone) {
                            if (Expired()) {
                                request.Abort();
                                yield break;
                            }
                            yield return null;
                        }
                        if (Expired() || request.responseCode != 200) yield break;
                        JObject hit;
                        try { hit = JObject.Parse(request.downloadHandler.text); }
                        catch (Newtonsoft.Json.JsonException) { yield break; }
                        guest.Actor = (string)hit["actor"];
                        var key = (string)hit["campaign"];
                        if (string.IsNullOrEmpty(guest.Actor) || string.IsNullOrEmpty(key) ||
                            campaignKey != null && campaignKey != key) yield break;
                        campaignKey = key;
                    }
                }
                if (pair[0].Actor != pair[1].Actor) OpenJoin(player, pair, campaignKey);
            } finally {
                resolvingJoin = false;
                if (!GroupActive && !Input.GetKeyDown(KeyCode.Escape)) JoinFailed(session);
            }
        }

        void OpenJoin(PlayerChat player, GroupGathering.Guest[] pair, string campaignKey)
        {
            // Keep the resident token live through identity resolution and UI
            // construction. Only transfer once the editor and both boards exist.
            var prior = EventSystem.current?.currentSelectedGameObject;
            var surface = SpeechSurface("Mirthwood Echoes • Join conversation", true);
            var rect = (RectTransform)surface.transform;
            var npc = pair[0].Npc;
            OverheadSpeech editor = null, board = null;
            try {
                editor = OverheadSpeech.Create(npc, rect, PlayerCharacterController.Instance);
                board = OverheadSpeech.Create(npc, rect);
                if (editor == null || board == null) return;
                editor.CreateEditor(Submit);
                if (!EventSystem.current || !editor.Input || !board.Follow() || !editor.Follow()) return;
                var other = OverheadSpeech.Create(pair[1].Npc, rect);
                if (other == null) return;
                other.Dispose();
                var prompts = player.ContextMenuUI ? player.ContextMenuUI.GetComponentsInChildren<Canvas>(true).Where(c => c.enabled).ToArray() : Array.Empty<Canvas>();
                editor.Edit("");
                if (!editor.Follow()) return;
                if (!ResidentSession.TryJoin(npc, out var partner, out var history) || partner != pair[1].Npc) return;
                root = surface;
                playerBubble = editor;
                npcBubble = board;
                resident = npc;
                person = npc.CharacterInfo.name;
                generation++;
                gathering = new GroupGathering(player.transform.position, groupProbe);
                foreach (var guest in pair) {
                    guest.Spot = guest.Npc.transform.position;
                    gathering.Guests.Add(guest);
                }
                groupCampaign = campaignKey;
                overheard = history;
                addressee = pair[0];
                groupReady = groupTyping = ready = true;
                DismissPassingLine();
                Plugin.Voices?.StopPlayingReactions();
                speech = new ConversationSpeech(host);
                previousSelection = prior;
                previousState = GameState.GetCurrentState(1);
                cursorVisible = Cursor.visible;
                cursorLock = Cursor.lockState;
                controlsGame = true;
                contextPrompts = prompts;
                foreach (var prompt in prompts) prompt.enabled = false;
                GameState.SetCurrentState(1, GameState.State.UI, false);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Edit("");
                JoinHint();
            } catch (Exception error) {
                Debug.LogWarning("Echoes could not open the conversation. " + error.GetBaseException().Message);
                if (root == surface) { Close(); surface = null; }
            } finally {
                if (root != surface && surface) {
                    if (editor != null && editor.Input && EventSystem.current?.currentSelectedGameObject == editor.Input.gameObject)
                        EventSystem.current.SetSelectedGameObject(prior);
                    editor?.Dispose();
                    board?.Dispose();
                    UnityEngine.Object.Destroy(surface);
                }
            }
        }

        void JoinHint() => playerBubble.Note("To " + addressee.Npc.CharacterInfo.name +
            "   •   Tab to switch   •   Enter to speak   •   Esc to leave");

        bool PairPresent() => gathering.Guests.Count == 2 &&
            gathering.Guests.All(g => WithinReach(g.Npc) && g.SameResident);
    }
}
