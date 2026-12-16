using HarmonyLib;
using _Mirthwood.Scripts.Demo.Chat;

namespace Mirthwood.Echoes
{
    internal static class SeedCommute
    {
        // Day 32 took about 78 game minutes on foot, before allowing for the
        // counter to activate and an existing chat to time out after loading.
        internal static int LeadMinutes(WorkRoster.Shift shift) =>
            shift.ResidentId == "8e0e32ff-4c3f-4c75-af76-72a763a6f6ba" ? 120 : 90;

        internal static void Install(Harmony hooks)
        {
            hooks.CreateClassProcessor(typeof(Search)).Patch();
            hooks.CreateClassProcessor(typeof(Start)).Patch();
            hooks.CreateClassProcessor(typeof(Continue)).Patch();
        }

        // Avoid walking away to find a partner before the native start check.
        [HarmonyPatch(typeof(NPCController), "FindNearbyChatController")]
        static class Search
        {
            static bool Prefix(NPCController __instance, NPCChatController ____chatController, ref bool __result)
            {
                if (!ResidentSchedule.SeedPriority(__instance) || !____chatController ||
                    ____chatController.IsChatting || GroupGathering.Holds(____chatController)) return true;
                __result = false;
                return false;
            }
        }

        static bool Defer(ChatController first, ChatController second)
        {
            if (!(first is NPCChatController a) || !(second is NPCChatController b) ||
                !a || !b || a == b || GroupGathering.Holds(a) || GroupGathering.Holds(b) ||
                !(a.Character is NPCController left) || !(b.Character is NPCController right) ||
                !left || !right) return false;

            return (ResidentSchedule.SeedPriority(left) && ResidentSchedule.SafeOrdinary(right)) ||
                   (ResidentSchedule.SeedPriority(right) && ResidentSchedule.SafeOrdinary(left));
        }

        // Another resident can still initiate, or have picked a partner earlier.
        [HarmonyPatch(typeof(NPCChatController), "CanStartChat")]
        static class Start
        {
            static void Postfix(ChatController __0, ChatController __1, ref bool __result)
            {
                if (__result && Defer(__0, __1)) __result = false;
            }
        }

        // A load can resume an exchange after the start check. Decline only the
        // next reciprocal NPC response. Native EndChat owns the idle timeout,
        // held items and movement. Never clear a target or force IsChatting.
        [HarmonyPatch(typeof(NPCChatController), "CanKeepChatting")]
        static class Continue
        {
            static void Postfix(ChatController __0, ChatController __1, ref bool __result)
            {
                if (__result && __0 && __1 && __0.chatTarget == __1 && __1.chatTarget == __0 &&
                    Defer(__0, __1)) __result = false;
            }
        }
    }
}
